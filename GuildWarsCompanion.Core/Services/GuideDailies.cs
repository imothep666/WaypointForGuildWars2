using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>
/// The steps of the unlock guides that the game lets an account take only so often a day, for
/// Today to list while the collection they belong to is under way.
///
/// Two such gates are hard enough to plan a week around (wiki, Skyscale Care and The Druid
/// Stone): the hatchling eats at most four times a day, for 12 feeds, and the druid runestone
/// that the four Druid Stone collections use up, 16 times on the way to Aurora, takes five
/// fragments, one from each of five vendors a day.
///
/// The feeds show in the collection's progress, so how many happened today is that progress less
/// what it was before the reset. Fragment purchases show nowhere in the API, so that row is a
/// reminder, not a count.
///
/// Pure, so the reading can be tested without a key.
/// </summary>
public static class GuideDailies
{
    /// <summary>Skyscale Care: one bit per feed after the first, the hatchling's food.</summary>
    public const int SkyscaleCare = 4671;

    public const int FeedsPerDay = 4;

    /// <summary>The Druid Stone, Awakening the Druid Stone, Sprouting the Druid Stone, A Henge Away from Home.</summary>
    public static readonly IReadOnlyList<int> DruidStone = [3402, 3445, 3447, 3436];

    /// <summary>
    /// What Skyscale Care stood at when today began: kept from earlier today, or else the last
    /// reading taken before the reset. Unknown on the first reading of a day that follows none,
    /// and then today's count starts from now.
    /// </summary>
    /// <param name="kept">The baseline stored earlier, as [reset day, count, 1 if known].</param>
    /// <param name="last">The last reading and when it was taken.</param>
    public static (int Count, bool Known) Baseline(
        int current, IReadOnlyList<int>? kept, (int Count, DateTimeOffset At)? last, DateTimeOffset reset)
    {
        if (kept is [var day, var count, var known] && day == Day(reset)) return (count, known == 1);
        if (last is { } before && before.At < reset) return (before.Count, true);

        return (current, false);
    }

    /// <summary>The reset a baseline belongs to, as a whole number for storing.</summary>
    public static int Day(DateTimeOffset reset) => (int)(reset.ToUnixTimeSeconds() / 86400);

    /// <summary>
    /// The rows for the account's progress, or none: a row only for a collection that is open
    /// and unfinished. An account that never started one is not told about it every morning.
    /// </summary>
    /// <param name="baseline">Skyscale Care at the start of today, from <see cref="Baseline"/>.</param>
    public static IReadOnlyList<TodayRow> Rows(
        IReadOnlyDictionary<int, AccountAchievement> progress, (int Count, bool Known)? baseline)
    {
        var rows = new List<TodayRow>();

        if (progress.TryGetValue(SkyscaleCare, out var care) && care.Unlocked != false && !care.Done)
        {
            var fed = baseline is { } start ? Math.Clamp(care.Current - start.Count, 0, FeedsPerDay) : 0;
            var line = L.F("Skyscale Care: {0} of {1}", care.Current, care.Max);

            rows.Add(new TodayRow(
                L.T("Feed the skyscale hatchling"), fed, FeedsPerDay,
                baseline is { Known: true } ? line : L.F("{0} · counted from your first look today", line),
                Route: "unlock-guide?key=skyscale"));
        }

        var stones = DruidStone.Select(id => progress.GetValueOrDefault(id)).ToList();
        var started = stones.Any(stone => stone is { } s && (s.Current > 0 || s.Done));
        if (started && stones[^1] is not { Done: true })
        {
            rows.Add(new TodayRow(
                L.T("Druid runestone fragments"), 0, 1,
                L.T("One a day from each of the four heart vendors in Draconis Mons for 1,050 karma, " +
                    "and from Supplymaster Hanjo for 1,000 unbound magic: five make a runestone."),
                Route: "unlock-guide?key=aurora", Figure: L.T("5 a day")));
        }

        return rows;
    }
}
