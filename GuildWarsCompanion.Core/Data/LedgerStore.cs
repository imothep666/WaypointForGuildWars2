using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace GuildWarsCompanion.Data;

/// <summary>
/// The account at one moment: each character's playtime and level, and the wallet. What a
/// session recap is the difference of.
/// </summary>
public sealed record LedgerPoint(
    DateTimeOffset At,
    IReadOnlyDictionary<string, (long Age, int Level)> Characters,
    IReadOnlyDictionary<int, long> Wallet)
{
    public long TotalAge => Characters.Values.Sum(character => character.Age);

    /// <summary>Whether a <see cref="LedgerDetail"/> was kept with this point.</summary>
    public bool HasDetail { get; init; }
}

/// <summary>
/// The rest of the account at a point: what it held and what it had done. Several requests, one
/// of them every character in full, so it is read only when the account changed since the last
/// one; see <see cref="Services.LedgerService.RecordAsync"/>. A part the key cannot read is null.
/// </summary>
/// <param name="Items">How many of each item: material storage, bank, shared slots, bags and
/// worn gear.</param>
/// <param name="Achievements">Every achievement done or repeated at least once.</param>
/// <param name="MasteryPoints">Mastery points earned, by the API's English region name.</param>
/// <param name="Masteries">Levels trained on each mastery track.</param>
/// <param name="Crafting">Each character's crafting rating, by discipline id.</param>
public sealed record LedgerDetail(
    IReadOnlyDictionary<int, int>? Items,
    IReadOnlyDictionary<int, AchievementMark>? Achievements,
    IReadOnlyList<VaultMark>? Vault,
    IReadOnlyDictionary<string, int>? MasteryPoints,
    IReadOnlyDictionary<int, int>? Masteries,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, int>>? Crafting);

/// <summary>An achievement's state: done, and how often a repeatable one was finished.</summary>
public sealed record AchievementMark(bool Done, int Repeated);

/// <summary>A Wizard's Vault objective, with its title as it was read: they change with the day.</summary>
public sealed record VaultMark(string Track, int Id, string Title, bool Done);

[JsonSerializable(typeof(LedgerDetail))]
internal partial class LedgerJson : JsonSerializerContext;

/// <summary>
/// Ledger points, a fortnight of them. Wiped with the key like the activity store: another
/// account's playtime says nothing about this one.
/// </summary>
public sealed class LedgerStore(string databasePath)
{
    public static readonly TimeSpan Kept = TimeSpan.FromDays(14);

    /// <summary>How long a day's wallet is kept: a year, and a little over so the year is whole.</summary>
    public const int DaysKept = 400;

    /// <summary>The zone a point's day is taken in; the phone's, but settable for tests.</summary>
    public TimeZoneInfo Zone { get; init; } = TimeZoneInfo.Local;

    private readonly string _connectionString =
        new SqliteConnectionStringBuilder { DataSource = databasePath }.ToString();

    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _initialized;

    private async Task<SqliteConnection> OpenAsync(CancellationToken ct)
    {
        if (!_initialized)
        {
            await _gate.WaitAsync(ct);
            try
            {
                if (!_initialized)
                {
                    await using var setup = new SqliteConnection(_connectionString);
                    await setup.OpenAsync(ct);
                    await using var command = setup.CreateCommand();
                    command.CommandText =
                        """
                        CREATE TABLE IF NOT EXISTS points (id INTEGER PRIMARY KEY AUTOINCREMENT, at INTEGER NOT NULL);
                        CREATE TABLE IF NOT EXISTS point_characters (
                            point_id INTEGER NOT NULL, name TEXT NOT NULL, age INTEGER NOT NULL, level INTEGER NOT NULL);
                        CREATE TABLE IF NOT EXISTS point_wallet (
                            point_id INTEGER NOT NULL, currency_id INTEGER NOT NULL, value INTEGER NOT NULL);
                        CREATE TABLE IF NOT EXISTS point_details (point_id INTEGER PRIMARY KEY, json TEXT NOT NULL);
                        CREATE INDEX IF NOT EXISTS ix_points_at ON points (at);
                        CREATE TABLE IF NOT EXISTS wallet_days (day INTEGER PRIMARY KEY, at INTEGER NOT NULL);
                        CREATE TABLE IF NOT EXISTS wallet_day_values (
                            day INTEGER NOT NULL, currency_id INTEGER NOT NULL, value INTEGER NOT NULL,
                            PRIMARY KEY (day, currency_id));
                        """;
                    await command.ExecuteNonQueryAsync(ct);
                    _initialized = true;
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    public async Task<DateTimeOffset?> LatestAtAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT MAX(at) FROM points";

        return await command.ExecuteScalarAsync(ct) is long at ? DateTimeOffset.FromUnixTimeSeconds(at) : null;
    }

    public async Task SaveAsync(LedgerPoint point, LedgerDetail? detail = null, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);

        long id;
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "INSERT INTO points (at) VALUES ($at); SELECT last_insert_rowid();";
            command.Parameters.AddWithValue("$at", point.At.ToUnixTimeSeconds());
            id = (long)(await command.ExecuteScalarAsync(ct))!;
        }

        foreach (var (name, (age, level)) in point.Characters)
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                "INSERT INTO point_characters (point_id, name, age, level) VALUES ($id, $name, $age, $level)";
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$name", name);
            command.Parameters.AddWithValue("$age", age);
            command.Parameters.AddWithValue("$level", level);
            await command.ExecuteNonQueryAsync(ct);
        }

        foreach (var (currency, value) in point.Wallet)
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                "INSERT INTO point_wallet (point_id, currency_id, value) VALUES ($id, $currency, $value)";
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$currency", currency);
            command.Parameters.AddWithValue("$value", value);
            await command.ExecuteNonQueryAsync(ct);
        }

        if (detail is not null)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO point_details (point_id, json) VALUES ($id, $json)";
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$json", JsonSerializer.Serialize(detail, LedgerJson.Default.LedgerDetail));
            await command.ExecuteNonQueryAsync(ct);
        }

        if (point.Wallet.Count > 0)
            await SaveDayAsync(connection, point, ct);

        // What is older than a fortnight goes with each new point, so the file never grows past it.
        await using (var prune = connection.CreateCommand())
        {
            prune.CommandText =
                """
                DELETE FROM point_details WHERE point_id IN (SELECT id FROM points WHERE at < $cut);
                DELETE FROM point_characters WHERE point_id IN (SELECT id FROM points WHERE at < $cut);
                DELETE FROM point_wallet WHERE point_id IN (SELECT id FROM points WHERE at < $cut);
                DELETE FROM points WHERE at < $cut;
                """;
            prune.Parameters.AddWithValue("$cut", (point.At - Kept).ToUnixTimeSeconds());
            await prune.ExecuteNonQueryAsync(ct);
        }

        await transaction.CommitAsync(ct);
    }

    /// <summary>The local day a moment falls on, as stored.</summary>
    private int DayOf(DateTimeOffset at) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Zone).DateTime).DayNumber;

    /// <summary>
    /// The wallet as the day's latest reading left it, replacing an earlier one that day. Kept
    /// for a year where the points themselves go after a fortnight, so a currency's history can
    /// reach back a year at one reading a day.
    /// </summary>
    private async Task SaveDayAsync(SqliteConnection connection, LedgerPoint point, CancellationToken ct)
    {
        var day = DayOf(point.At);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText =
                """
                DELETE FROM wallet_day_values WHERE day = $day;
                INSERT INTO wallet_days (day, at) VALUES ($day, $at)
                ON CONFLICT(day) DO UPDATE SET at = $at;
                DELETE FROM wallet_day_values WHERE day < $cut;
                DELETE FROM wallet_days WHERE day < $cut;
                """;
            command.Parameters.AddWithValue("$day", day);
            command.Parameters.AddWithValue("$at", point.At.ToUnixTimeSeconds());
            command.Parameters.AddWithValue("$cut", day - DaysKept);
            await command.ExecuteNonQueryAsync(ct);
        }

        foreach (var (currency, value) in point.Wallet)
        {
            await using var command = connection.CreateCommand();
            command.CommandText =
                "INSERT INTO wallet_day_values (day, currency_id, value) VALUES ($day, $currency, $value)";
            command.Parameters.AddWithValue("$day", day);
            command.Parameters.AddWithValue("$currency", currency);
            command.Parameters.AddWithValue("$value", value);
            await command.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>
    /// One point a day, oldest first: the wallet at each day's last reading, with no characters.
    ///
    /// The table is new with this release, so a phone that has kept points without it fills it
    /// from them on the first read; the points' own fortnight is all there is to fill it from.
    /// </summary>
    public async Task<List<LedgerPoint>> DaysAsync(CancellationToken ct = default)
    {
        var points = await LoadAsync(ct);

        await using var connection = await OpenAsync(ct);

        await using (var count = connection.CreateCommand())
        {
            count.CommandText = "SELECT COUNT(*) FROM wallet_days";
            if ((long)(await count.ExecuteScalarAsync(ct))! == 0 && points.Any(point => point.Wallet.Count > 0))
            {
                await using var transaction = await connection.BeginTransactionAsync(ct);
                foreach (var point in points.Where(point => point.Wallet.Count > 0))
                    await SaveDayAsync(connection, point, ct);
                await transaction.CommitAsync(ct);
            }
        }

        var times = new SortedDictionary<long, DateTimeOffset>();
        var wallets = new Dictionary<long, Dictionary<int, long>>();

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT day, at FROM wallet_days";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                times[reader.GetInt64(0)] = DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1));
                wallets[reader.GetInt64(0)] = [];
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT day, currency_id, value FROM wallet_day_values";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                if (wallets.TryGetValue(reader.GetInt64(0), out var into))
                    into[reader.GetInt32(1)] = reader.GetInt64(2);
        }

        return times
            .Select(pair => new LedgerPoint(pair.Value, new Dictionary<string, (long, int)>(), wallets[pair.Key]))
            .ToList();
    }

    /// <summary>Every point kept, oldest first.</summary>
    public async Task<List<LedgerPoint>> LoadAsync(CancellationToken ct = default)
    {
        var times = new Dictionary<long, DateTimeOffset>();
        var characters = new Dictionary<long, Dictionary<string, (long, int)>>();
        var wallets = new Dictionary<long, Dictionary<int, long>>();
        var detailed = new HashSet<long>();

        await using var connection = await OpenAsync(ct);

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT id, at FROM points ORDER BY at, id";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                var id = reader.GetInt64(0);
                times[id] = DateTimeOffset.FromUnixTimeSeconds(reader.GetInt64(1));
                characters[id] = [];
                wallets[id] = [];
            }
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT point_id, name, age, level FROM point_characters";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                if (characters.TryGetValue(reader.GetInt64(0), out var into))
                    into[reader.GetString(1)] = (reader.GetInt64(2), reader.GetInt32(3));
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT point_id, currency_id, value FROM point_wallet";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                if (wallets.TryGetValue(reader.GetInt64(0), out var into))
                    into[reader.GetInt32(1)] = reader.GetInt64(2);
        }

        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT point_id FROM point_details";
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
                detailed.Add(reader.GetInt64(0));
        }

        return times
            .OrderBy(pair => pair.Value).ThenBy(pair => pair.Key)
            .Select(pair => new LedgerPoint(pair.Value, characters[pair.Key], wallets[pair.Key])
            {
                HasDetail = detailed.Contains(pair.Key)
            })
            .ToList();
    }

    /// <summary>The detail kept with the point taken at <paramref name="at"/>, or null.</summary>
    public async Task<LedgerDetail?> DetailAsync(DateTimeOffset at, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT d.json FROM point_details d JOIN points p ON p.id = d.point_id
            WHERE p.at = $at ORDER BY p.id DESC LIMIT 1
            """;
        command.Parameters.AddWithValue("$at", at.ToUnixTimeSeconds());

        return await command.ExecuteScalarAsync(ct) is string json
            ? JsonSerializer.Deserialize(json, LedgerJson.Default.LedgerDetail)
            : null;
    }

    /// <summary>
    /// Drops every detail but those taken at <paramref name="keep"/>. A detail is tens of
    /// kilobytes, and only the ones sessions are measured from and to are ever read again.
    /// </summary>
    public async Task KeepDetailsAsync(IReadOnlyCollection<DateTimeOffset> keep, CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();

        var names = keep.Select((at, i) =>
        {
            command.Parameters.AddWithValue($"$k{i}", at.ToUnixTimeSeconds());
            return $"$k{i}";
        }).ToList();

        command.CommandText = names.Count == 0
            ? "DELETE FROM point_details"
            : "DELETE FROM point_details WHERE point_id NOT IN " +
              $"(SELECT id FROM points WHERE at IN ({string.Join(", ", names)}))";

        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task ClearAsync(CancellationToken ct = default)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "DELETE FROM point_details; DELETE FROM point_characters; DELETE FROM point_wallet; DELETE FROM points; " +
            "DELETE FROM wallet_day_values; DELETE FROM wallet_days;";
        await command.ExecuteNonQueryAsync(ct);
    }
}
