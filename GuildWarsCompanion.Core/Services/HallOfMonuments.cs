using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>A tiered Hall of Monuments track: a category's mastery, the hall's own, the Eye's services.</summary>
/// <param name="Next">The next tier's count, or null once the last is reached.</param>
public sealed record MonumentTrack(int Id, string Name, int Current, int Max, int? Next, bool Done)
{
    public string Line => Done
        ? L.F("All {0}", Max)
        : Next is { } next && next < Max
            ? L.F("{0} of {1} · next at {2}", Current, Max, next)
            : L.F("{0} of {1}", Current, Max);

    public double Fraction => Max <= 0 ? 0 : Math.Clamp((double)Current / Max, 0, 1);

    public string Route => $"achievement?id={Id}";

    /// <summary>Brass for a track still to climb; quiet once it is done.</summary>
    public Color EdgeColor => Done ? Theme.Banked : Theme.Brass;
}

/// <summary>An objective not done yet, which opens its achievement.</summary>
public sealed record MonumentObjective(int Id, string Name)
{
    public string Route => $"achievement?id={Id}";
}

/// <summary>One category of objectives: how many are done, and the ones still open.</summary>
public sealed record MonumentCategory(string Name, int Done, int Total, IReadOnlyList<MonumentObjective> Open)
{
    public string Heading => Name.ToUpper(System.Globalization.CultureInfo.CurrentCulture);

    public string Summary => Done >= Total ? L.F("All {0} done", Total) : L.F("{0} of {1} done", Done, Total);
}

/// <summary>The original Guild Wars' Hall of Monuments: its points, and the next title they reach.</summary>
public sealed record MonumentLegacy(int Points, string? NextTitle, int? NextAt)
{
    public string Line => NextTitle is { } title && NextAt is { } at
        ? L.F("{0} points · next title, {1}, at {2}", Points, title, at)
        : L.F("{0} points · every title earned", Points);
}

public sealed record MonumentsView(
    IReadOnlyList<MonumentTrack> Tracks, IReadOnlyList<MonumentCategory> Categories, MonumentLegacy? Legacy);

/// <summary>One category of the group as read: its name, its place in the panel and its achievements.</summary>
public sealed record MonumentSource(int Id, string Name, int Order, IReadOnlyList<int> Achievements);

/// <summary>
/// The Hall of Monuments, which came with the revamped Eye of the North on 2026-12-08.
///
/// The API has no endpoint of its own for it: the hall is an achievement group, "Hall of
/// Monuments", and everything is an achievement in it. Each objective is one with a single tier
/// of 2, done on the account once earned; each objective category has a tiered "Monument to …
/// Mastery" that counts them, and those sit with the hall's other tracks in Monuments: Guild Wars
/// 2. Monuments: Guild Wars is the original game's hall, counted in points. Categories added later
/// (Central Tyria is due in February 2027) are read from the group and appear on their own.
///
/// Pure, so the reading can be tested without a key.
/// </summary>
public static class HallOfMonuments
{
    public const string Group = "A36040F2-3C38-4378-A065-E7D3C96D5194";

    /// <summary>Monuments: Guild Wars 2, the tracks.</summary>
    public const int Tracks = 500;

    /// <summary>Monuments: Guild Wars, the original game's hall.</summary>
    public const int Legacy = 11;

    /// <param name="progress">The account's achievements; null when unreadable, and all reads as not started.</param>
    public static MonumentsView Read(
        IReadOnlyList<MonumentSource> categories, IReadOnlyDictionary<int, Achievement> details,
        IReadOnlyDictionary<int, AccountAchievement>? progress)
    {
        AccountAchievement? Of(int id) => progress?.GetValueOrDefault(id);
        string Name(int id) => details.GetValueOrDefault(id)?.Name ?? $"#{id}";

        var tracks = categories
            .Where(category => category.Id == Tracks)
            .SelectMany(category => category.Achievements)
            .Select(id => details.GetValueOrDefault(id))
            .OfType<Achievement>()
            .Where(achievement => !IsObjective(achievement) && achievement.Tiers is { Count: > 0 })
            .Select(achievement => Track(achievement, Of(achievement.Id)))
            .OrderBy(track => track.Done)
            .ThenByDescending(track => track.Fraction)
            .ToList();

        var objectives = categories
            .Where(category => category.Id is not Tracks and not Legacy)
            .OrderBy(category => category.Order)
            .Select(category =>
            {
                var done = category.Achievements.Count(id => Of(id)?.Done == true);
                var open = category.Achievements
                    .Where(id => Of(id)?.Done != true)
                    .Select(id => new MonumentObjective(id, Name(id)))
                    .OrderBy(objective => objective.Name, StringComparer.CurrentCulture)
                    .ToList();

                return new MonumentCategory(category.Name, done, category.Achievements.Count, open);
            })
            .ToList();

        var legacy = categories.FirstOrDefault(category => category.Id == Legacy) is { } old
            ? LegacyOf(old, details, Of)
            : null;

        return new MonumentsView(tracks, objectives, legacy);
    }

    /// <summary>An objective: one tier of 2 and no reward of its own, the hall's "claim" shape.</summary>
    private static bool IsObjective(Achievement achievement) =>
        achievement.Tiers is [{ Count: 2 }] && achievement.Rewards is null or { Count: 0 };

    private static MonumentTrack Track(Achievement achievement, AccountAchievement? account)
    {
        var tiers = achievement.Tiers!.Select(tier => tier.Count).ToList();
        var max = tiers[^1];
        var done = account?.Done == true;
        var current = done ? max : Math.Clamp(account?.Current ?? 0, 0, max);
        int? next = tiers.FirstOrDefault(count => count > current) is var found && found > 0 ? found : null;

        return new MonumentTrack(achievement.Id, achievement.Name, current, max, next, done || current >= max);
    }

    /// <summary>
    /// The points are what every one of the old hall's point titles counts; the next title is the
    /// first not reached. "God Walking Amongst Mortals" sits in the same category but is a title
    /// earned in Guild Wars itself, a single tier of 1, and is not a step on the points ladder.
    /// </summary>
    private static MonumentLegacy LegacyOf(
        MonumentSource category, IReadOnlyDictionary<int, Achievement> details, Func<int, AccountAchievement?> of)
    {
        var titles = category.Achievements
            .Select(id => details.GetValueOrDefault(id))
            .OfType<Achievement>()
            .Where(achievement => achievement.Tiers is { Count: > 0 } tiers && tiers[^1].Count > 1)
            .OrderBy(achievement => achievement.Tiers![^1].Count)
            .ToList();

        var points = titles.Select(achievement => of(achievement.Id) is { } account
                ? account.Done ? achievement.Tiers![^1].Count : account.Current
                : 0)
            .DefaultIfEmpty(0)
            .Max();

        var next = titles.FirstOrDefault(achievement => of(achievement.Id)?.Done != true);

        return new MonumentLegacy(points, next?.Name, next?.Tiers![^1].Count);
    }
}

/// <summary>
/// Reads the hall: the group's categories, their achievements and the account's progress. The
/// catalogue halves are kept for offline use like everything else that only changes with a release.
/// </summary>
public sealed class HallOfMonumentsService(Gw2Client client, OfflineReader offline, AchievementGuideService achievements)
{
    public async Task<(MonumentsView View, bool ProgressRead)> GetAsync(CancellationToken ct = default)
    {
        var groups = (await offline.ReadAsync(
            "achievements/groups", Gw2JsonContext.Default.ListAchievementGroup,
            client.GetAchievementGroupsAsync, ct)).Value;

        var ids = groups.FirstOrDefault(group =>
                      string.Equals(group.Id, HallOfMonuments.Group, StringComparison.OrdinalIgnoreCase))?.Categories
                  ?? [];

        var categories = (await offline.ReadAsync(
                "hom/categories", Gw2JsonContext.Default.ListAchievementCategory,
                token => client.GetAchievementCategoriesAsync(ids, token), ct)).Value
            .Select(category => new MonumentSource(
                category.Id, category.Name, category.Order,
                [.. (category.Achievements ?? []).Select(entry => entry.Id)]))
            .ToList();

        var achievementIds = categories.SelectMany(category => category.Achievements).Distinct().ToList();
        var details = (await offline.ReadAsync(
                "hom/achievements", Gw2JsonContext.Default.ListAchievement,
                token => client.GetAchievementsAsync(achievementIds, token), ct)).Value
            .ToDictionary(achievement => achievement.Id);

        var progress = await achievements.ProgressAsync(fresh: true, ct: ct);

        return (HallOfMonuments.Read(categories, details, progress), progress is not null);
    }
}
