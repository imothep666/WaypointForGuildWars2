using GuildWarsCompanion.Data;
using GuildWarsCompanion.Services;
using Microsoft.Data.Sqlite;
using Xunit;

namespace GuildWarsCompanion.Tests;

/// <summary>The day table that carries a currency's history past the ledger's fortnight.</summary>
public class CurrencyYearTests : IDisposable
{
    private const int Karma = 2;
    private static readonly DateTimeOffset Noon = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _database = Path.Combine(Path.GetTempPath(), $"gw2-days-{Guid.NewGuid():N}.db3");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_database);
    }

    private static LedgerPoint At(DateTimeOffset at, long karma) =>
        new(at, new Dictionary<string, (long, int)>(), new Dictionary<int, long> { [Karma] = karma, [1] = 500 });

    private LedgerStore Store() => new(_database) { Zone = TimeZoneInfo.Utc };

    [Fact]
    public async Task A_day_keeps_its_last_reading_and_outlives_the_points()
    {
        var store = Store();

        await store.SaveAsync(At(Noon, 100));
        await store.SaveAsync(At(Noon.AddHours(5), 140));
        await store.SaveAsync(At(Noon.AddDays(20), 300));

        var days = await store.DaysAsync();

        // The fortnight-old points are gone; their day is not.
        Assert.Single(await store.LoadAsync());
        Assert.Equal([140L, 300L], days.Select(day => day.Wallet[Karma]));
        Assert.Equal(Noon.AddHours(5), days[0].At);
    }

    [Fact]
    public async Task A_point_without_a_wallet_leaves_the_day_alone()
    {
        var store = Store();

        await store.SaveAsync(At(Noon, 100));
        await store.SaveAsync(new LedgerPoint(Noon.AddHours(1), new Dictionary<string, (long, int)>(), new Dictionary<int, long>()));

        Assert.Equal(100, Assert.Single(await store.DaysAsync()).Wallet[Karma]);
    }

    [Fact]
    public async Task Days_older_than_the_year_are_dropped()
    {
        var store = Store();

        await store.SaveAsync(At(Noon, 100));
        await store.SaveAsync(At(Noon.AddDays(LedgerStore.DaysKept + 1), 200));

        Assert.Equal(200, Assert.Single(await store.DaysAsync()).Wallet[Karma]);
    }

    [Fact]
    public async Task A_ledger_from_before_the_table_fills_it_on_the_first_read()
    {
        // Points saved by the last release, which had no day table: emptied afterwards here.
        var store = Store();
        await store.SaveAsync(At(Noon, 100));
        await store.SaveAsync(At(Noon.AddDays(1), 120));

        await using (var connection = new SqliteConnection($"Data Source={_database}"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM wallet_day_values; DELETE FROM wallet_days;";
            await command.ExecuteNonQueryAsync();
        }

        Assert.Equal([100L, 120L], (await store.DaysAsync()).Select(day => day.Wallet[Karma]));
    }

    [Fact]
    public async Task Clearing_the_ledger_for_another_account_clears_its_days_too()
    {
        var store = Store();
        await store.SaveAsync(At(Noon, 100));

        await store.ClearAsync();

        Assert.Empty(await store.DaysAsync());
    }

    [Fact]
    public void The_days_stand_in_only_before_the_ledgers_own_points()
    {
        var days = new[] { At(Noon, 1), At(Noon.AddDays(1), 2), At(Noon.AddDays(2), 3) };
        var points = new[] { At(Noon.AddDays(1).AddHours(-1), 9), At(Noon.AddDays(2), 10) };

        var merged = CurrencyHistory.Merge(days, points);

        Assert.Equal([1L, 9L, 10L], merged.Select(point => point.Wallet[Karma]));
        Assert.Equal(days, CurrencyHistory.Merge(days, []));
    }

    [Fact]
    public void A_year_is_twelve_months_each_with_its_net_change()
    {
        var points = new[]
        {
            At(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero), 100),
            At(new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero), 400),
            At(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero), 350)
        };

        var months = CurrencyHistory.Months(points, Karma, new DateTime(2026, 12, 21), 12, TimeZoneInfo.Utc);

        Assert.Equal(12, months.Count);
        Assert.Equal(new DateTime(2026, 1, 1), months[0].Day);
        Assert.Equal(0, months[0].Change);
        Assert.Equal(300, months[10].Change);
        Assert.Equal(-50, months[11].Change);
    }

    [Fact]
    public void A_month_of_bars_labels_only_every_fifth_day()
    {
        var points = new[] { At(Noon, 1) };

        var days = CurrencyHistory.Days(points, Karma, new DateTime(2026, 12, 30), 30, TimeZoneInfo.Utc);

        Assert.Equal(30, days.Count);
        Assert.Equal(["1", "5", "10", "15", "20", "25"], days.Select(day => day.Label).Where(label => label != ""));
    }
}
