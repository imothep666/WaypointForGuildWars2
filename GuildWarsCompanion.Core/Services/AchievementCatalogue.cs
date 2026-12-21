using GuildWarsCompanion.Data;
using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>
/// One achievement as the search knows it: its name in the phone's language and in English, and
/// where it sits in the game's panel — the group ("Story Journal") and the category under it.
/// An achievement listed under two categories has an entry in each.
///
/// <see cref="RewardItems"/> are the items finishing it gives: the only way to ask "what unlocks
/// this converter?", since the API links an achievement to its reward and never the other way.
/// </summary>
public sealed record AchievementEntry(
    int Id, string Name, string? EnglishName, string Category, string? Icon,
    int CategoryId = 0, string Group = "", string? CategoryIcon = null,
    IReadOnlyList<int>? RewardItems = null);

/// <summary>One heading of the game's achievement panel, and what is under it.</summary>
public sealed record PanelCategory(int Id, string Name, string? Icon, IReadOnlyList<AchievementEntry> Entries);

/// <summary>One group of the panel — "Story Journal", "Heart of Thorns" — with its categories in order.</summary>
public sealed record PanelGroup(string Name, IReadOnlyList<PanelCategory> Categories);

/// <summary>
/// Matching a typed name against every achievement. Pure, so it is tested without a database.
/// </summary>
public static class AchievementSearch
{
    /// <summary>
    /// Achievements whose name contains what was typed, a name that starts with it first.
    ///
    /// Contains rather than starts-with, as on the map picker: "explorer" is how somebody looks for
    /// Maguuma Explorer. The English name counts as much as the phone's own, because guides and
    /// the wiki use it. An empty term finds nothing: eight thousand rows are not a list.
    /// </summary>
    public static IReadOnlyList<AchievementEntry> Search(IReadOnlyList<AchievementEntry> all, string term)
    {
        var wanted = term.Trim();

        if (wanted.Length == 0) return [];

        bool Has(string? name) => name?.Contains(wanted, StringComparison.CurrentCultureIgnoreCase) == true;
        bool Starts(string? name) => name?.StartsWith(wanted, StringComparison.CurrentCultureIgnoreCase) == true;

        return [.. all
            .Where(entry => Has(entry.Name) || Has(entry.EnglishName))
            .DistinctBy(entry => entry.Id)
            .OrderByDescending(entry => Starts(entry.Name) || Starts(entry.EnglishName))
            .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// The panel's groups that hold nothing to aim for: Daily rotates every day, and Historical is
    /// what can no longer be done. Matched by id, which is the same in every language.
    /// </summary>
    public static readonly IReadOnlySet<string> SkippedGroups = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "18DB115A-8637-4290-A636-821362A3C4A8", // Daily
        "A9F7378E-9C8A-48CC-9505-3094E661D5F6"  // Historical
    };

    /// <summary>Flags of achievements that reset, which are a chore for today rather than a goal.</summary>
    private static readonly HashSet<string> Recurring = new(StringComparer.OrdinalIgnoreCase)
    {
        "Daily", "Weekly", "Monthly"
    };

    /// <summary>
    /// The catalogue as the game's panel lays it out: groups, each with its categories, each with
    /// its achievements, all in the panel's order. A category left empty — every one in it a
    /// daily — is not shown.
    /// </summary>
    public static IReadOnlyList<PanelGroup> Panel(IReadOnlyList<AchievementEntry> all) =>
        [.. all
            .GroupBy(entry => entry.Group)
            .Select(group => new PanelGroup(
                group.Key,
                [.. group
                    .GroupBy(entry => entry.CategoryId)
                    .Select(category => new PanelCategory(
                        category.Key, category.First().Category, category.First().CategoryIcon,
                        [.. category]))]))];

    /// <summary>
    /// The catalogue in the panel's order: group, then category, then the category's own order.
    ///
    /// Only achievements that sit under a heading are kept. The API still serves thousands that
    /// the game no longer lists anywhere, and a search that offers one sends somebody after a
    /// goal that does not exist.
    /// </summary>
    public static IReadOnlyList<AchievementEntry> Build(
        IReadOnlyList<AchievementGroup> groups, IReadOnlyList<AchievementCategory> categories,
        IReadOnlyDictionary<int, Achievement> achievements, IReadOnlyDictionary<int, string>? english)
    {
        var byId = categories.ToDictionary(category => category.Id);
        var entries = new List<AchievementEntry>();

        foreach (var group in groups.Where(group => !SkippedGroups.Contains(group.Id)).OrderBy(group => group.Order))
        {
            var held = (group.Categories ?? [])
                .Select(id => byId.GetValueOrDefault(id))
                .OfType<AchievementCategory>()
                .OrderBy(category => category.Order);

            foreach (var category in held)
            {
                // Once per category: the panel sometimes lists one twice under the same heading.
                var seen = new HashSet<int>();

                foreach (var listed in category.Achievements ?? [])
                {
                    if (!achievements.TryGetValue(listed.Id, out var achievement)) continue;
                    if (achievement.Flags?.Any(Recurring.Contains) == true) continue;
                    if (!seen.Add(achievement.Id)) continue;

                    entries.Add(new AchievementEntry(
                        achievement.Id,
                        achievement.Name,
                        english?.GetValueOrDefault(achievement.Id),
                        category.Name,
                        achievement.Icon ?? category.Icon,
                        category.Id,
                        group.Name,
                        category.Icon,
                        RewardItemsOf(achievement)));
                }
            }
        }

        return entries;
    }

    private static IReadOnlyList<int>? RewardItemsOf(Achievement achievement)
    {
        var items = (achievement.Rewards ?? [])
            .Where(reward => reward.Type == "Item" && reward.Id is not null)
            .Select(reward => reward.Id!.Value)
            .Distinct()
            .ToList();

        return items.Count > 0 ? items : null;
    }

    /// <summary>
    /// Which achievement gives each item, for the items some achievement gives. Where two do, the
    /// first in the panel's order serves; an achievement under two headings counts once.
    /// </summary>
    public static IReadOnlyDictionary<int, AchievementEntry> Rewarding(IEnumerable<AchievementEntry> entries)
    {
        var by = new Dictionary<int, AchievementEntry>();

        foreach (var entry in entries)
            foreach (var item in entry.RewardItems ?? [])
                by.TryAdd(item, entry);

        return by;
    }
}

/// <summary>
/// Every achievement in the game, by name, so any of them can be found and made a goal, not only
/// the ones already part-done.
///
/// <b>Read once per build.</b> The API has no search, so finding "Maguuma Explorer" by name means
/// holding every name: the panel's headings in one request, then the achievements under them two
/// hundred at a time — about forty requests, and as many again for the English names on a phone in
/// another language. That is a few megabytes, asked for the first time somebody searches and kept
/// in <see cref="Gw2Cache"/> until ArenaNet ships a build, which is when new ones arrive.
/// </summary>
public sealed class AchievementCatalogue(Gw2Client api, Gw2Cache cache)
{
    private IReadOnlyList<AchievementEntry>? _entries;

    /// <summary>The fill under way, shared by every caller until it ends.</summary>
    private Task<IReadOnlyList<AchievementEntry>>? _fill;

    private readonly Lock _lock = new();

    /// <summary>What the last fill did, when it could not do the usual thing.</summary>
    public string? Note { get; private set; }

    /// <summary>Whether the list is in hand, so a screen can say a first search will take a moment.</summary>
    public bool IsLoaded => _entries is not null;

    /// <summary>Requests made of requests to make, while a fill is running.</summary>
    public (int Done, int Total) Progress { get; private set; }

    /// <summary>Raised as each request of a fill comes back, from whichever thread it did.</summary>
    public event Action? ProgressChanged;

    /// <summary>
    /// The whole list, read from the cache or, failing that, from the API.
    ///
    /// The fill is not the caller's to cancel. A search box starts a new search on every keystroke
    /// and gives up the last; were the fill tied to it, typing "maguuma" would start the forty
    /// requests seven times and finish none. Callers stop waiting; the fill carries on.
    /// </summary>
    public Task<IReadOnlyList<AchievementEntry>> AllAsync(CancellationToken ct = default)
    {
        if (_entries is { } held) return Task.FromResult(held);

        lock (_lock) _fill ??= FillAsync();

        return _fill.WaitAsync(ct);
    }

    private async Task<IReadOnlyList<AchievementEntry>> FillAsync()
    {
        try
        {
            if (await cache.HasAchievementCatalogueAsync())
                return _entries = await cache.GetAchievementCatalogueAsync();

            var entries = await FetchAsync(CancellationToken.None);

            await cache.SaveAchievementCatalogueAsync(entries);
            Note = null;

            return _entries = entries;
        }
        catch (Gw2ApiException ex)
        {
            Note = ex.Kind == Gw2ErrorKind.Network
                ? L.T("No connection, and the achievement list has not been read yet. Search once " +
                      "with a connection and it works offline from then on.")
                : L.F("The achievement list could not be read — {0}", ex.Message);

            return [];
        }
        finally
        {
            // A failed fill is tried again on the next search; a finished one is never needed again.
            lock (_lock) _fill = null;
        }
    }

    /// <summary>The panel's groups and categories. See <see cref="AchievementSearch.Panel"/>.</summary>
    public async Task<IReadOnlyList<PanelGroup>> PanelAsync(CancellationToken ct = default) =>
        AchievementSearch.Panel(await AllAsync(ct));

    /// <summary>One category of the panel, or null when the catalogue has none by that id.</summary>
    public async Task<PanelCategory?> CategoryAsync(int id, CancellationToken ct = default) =>
        (await PanelAsync(ct)).SelectMany(group => group.Categories).FirstOrDefault(category => category.Id == id);

    /// <summary>Achievements whose name contains what was typed. See <see cref="AchievementSearch.Search"/>.</summary>
    public async Task<IReadOnlyList<AchievementEntry>> SearchAsync(string term, CancellationToken ct = default) =>
        AchievementSearch.Search(await AllAsync(ct), term);

    /// <summary>
    /// One achievement as the catalogue has it, when the catalogue is in hand. Never starts a
    /// fill: a guide page opened from the closest list must not cost forty requests.
    /// </summary>
    public AchievementEntry? Entry(int id) =>
        _entries?.FirstOrDefault(entry => entry.Id == id);

    private IReadOnlyDictionary<int, AchievementEntry>? _rewarding;

    /// <summary>
    /// The achievement that gives each item. Reads the whole list, so the first time on a phone
    /// it costs the fill a first search would.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, AchievementEntry>> RewardingAsync(CancellationToken ct = default)
    {
        if (_rewarding is { } held) return held;

        var all = await AllAsync(ct);
        var rewarding = AchievementSearch.Rewarding(all);

        // An empty list is a fill that failed; it is tried again next time, so not kept.
        if (all.Count > 0) _rewarding = rewarding;

        return rewarding;
    }

    /// <summary>Requests in flight at once during a fill. Measured: eight pages took 3.6 seconds
    /// together, where one alone takes three. The client's rate limit still paces them.</summary>
    private const int Parallel = 6;

    private async Task<IReadOnlyList<AchievementEntry>> FetchAsync(CancellationToken ct)
    {
        var groups = await RetryAsync(() => api.GetAchievementGroupsAsync(ct), ct);
        var categories = await RetryAsync(() => api.GetAchievementCategoriesAsync(ct), ct);
        var ids = await RetryAsync(() => api.GetAchievementIdsAsync(ct), ct);

        var pages = (ids.Count + Gw2Client.MaxIdsPerRequest - 1) / Gw2Client.MaxIdsPerRequest;
        var english = api.Language != Gw2Language.English;

        // Every page in the phone's language, and again in English when that is another.
        var work = Enumerable.Range(0, pages)
            .SelectMany(page => english
                ? new[] { (Page: page, Language: (string?)null), (Page: page, Language: (string?)Gw2Language.English) }
                : [(Page: page, Language: (string?)null)])
            .ToList();

        var achievements = new System.Collections.Concurrent.ConcurrentDictionary<int, Achievement>();
        var englishNames = new System.Collections.Concurrent.ConcurrentDictionary<int, string>();
        var done = 0;

        Report(0, work.Count);

        await System.Threading.Tasks.Parallel.ForEachAsync(work,
            new ParallelOptions { MaxDegreeOfParallelism = Parallel, CancellationToken = ct },
            async (step, token) =>
            {
                foreach (var achievement in await RetryAsync(
                             () => api.GetAchievementPageAsync(step.Page, step.Language, token), token))
                {
                    if (step.Language is null) achievements[achievement.Id] = achievement;
                    else englishNames[achievement.Id] = achievement.Name;
                }

                Report(Interlocked.Increment(ref done), work.Count);
            });

        // On an English phone the name is the English name; the wiki lookup reads it from there.
        IReadOnlyDictionary<int, string> names = english
            ? englishNames
            : achievements.ToDictionary(pair => pair.Key, pair => pair.Value.Name);

        return AchievementSearch.Build(groups, categories, achievements, names);
    }

    /// <summary>
    /// One request, tried twice. The API now and then takes longer than the client waits — the
    /// category list once took over twenty seconds where it usually takes one — and one slow
    /// answer out of ninety should not cost the whole fill.
    /// </summary>
    private static async Task<T> RetryAsync<T>(Func<Task<T>> request, CancellationToken ct)
    {
        try
        {
            return await request();
        }
        catch (Gw2ApiException ex) when (ex.Kind is Gw2ErrorKind.Network or Gw2ErrorKind.ServiceUnavailable
                                             or Gw2ErrorKind.RateLimited)
        {
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            return await request();
        }
    }

    private void Report(int done, int total)
    {
        Progress = (done, total);
        ProgressChanged?.Invoke();
    }
}
