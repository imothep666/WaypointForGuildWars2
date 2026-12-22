using GuildWarsCompanion.Data;
using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>
/// One line of a guide: a tier, a reward or an achievement that has to come first. Lines with a
/// <see cref="Route"/> open something — an item's page, another achievement's guide.
/// </summary>
public sealed record GoalLine(
    string Text, bool Done, string? Route = null, string? IconUrl = null, string? Note = null)
{
    public bool CanOpen => Route is not null;
    public bool HasIcon => !string.IsNullOrWhiteSpace(IconUrl);
    public bool HasNote => !string.IsNullOrWhiteSpace(Note);

    /// <summary>Quiet once done; brass while it is still ahead.</summary>
    public Color EdgeColor => Done ? Theme.Banked : Theme.Brass;
}

/// <summary>One achievement, opened as a goal: where it stands, and what it takes.</summary>
public sealed record AchievementGuide(
    int Id,
    string Name,
    string EnglishName,
    string? IconUrl,
    string? Category,
    string? Flavor,
    string? Requirement,
    string? LockedText,
    string StateText,
    double Fraction,
    bool Done,
    IReadOnlyList<GoalLine> Tiers,
    IReadOnlyList<GoalLine> Rewards,
    IReadOnlyList<GoalLine> Prerequisites,
    bool HasChecklist,
    int Current = 0)
{
    public bool HasIcon => !string.IsNullOrWhiteSpace(IconUrl);
    public bool HasCategory => !string.IsNullOrWhiteSpace(Category);
    public bool HasFlavor => !string.IsNullOrWhiteSpace(Flavor);
    public bool HasRequirement => !string.IsNullOrWhiteSpace(Requirement);
    public bool HasLockedText => !string.IsNullOrWhiteSpace(LockedText);

    /// <summary>A single tier says nothing the progress line has not; two or more are a ladder.</summary>
    public bool HasTiers => Tiers.Count > 1;

    public bool HasRewards => Rewards.Count > 0;
    public bool HasPrerequisites => Prerequisites.Count > 0;
}

/// <summary>A search result: what it is called, where it sits, and how far along it is.</summary>
public sealed record FoundAchievement(int Id, string Name, string Under, string? IconUrl, bool Done)
{
    public bool HasIcon => !string.IsNullOrWhiteSpace(IconUrl);
    public Color EdgeColor => Done ? Theme.Banked : Theme.Brass;
}

/// <summary>One heading of the panel, to browse: how much of it is done, when that is known.</summary>
public sealed record CategoryRow(int Id, string Name, string? IconUrl, string Under, bool AllDone)
{
    public bool HasIcon => !string.IsNullOrWhiteSpace(IconUrl);
    public Color EdgeColor => AllDone ? Theme.Banked : Theme.Brass;
}

/// <summary>One group of the panel, to browse.</summary>
public sealed record CategoryGroup(string Name, IReadOnlyList<CategoryRow> Categories)
{
    /// <summary>In capitals, as every heading in the app is.</summary>
    public string Heading => Name.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
}

/// <summary>
/// The pure half of a guide, kept apart from the fetching so it is tested on its own.
/// </summary>
public static class AchievementGuides
{
    /// <summary>
    /// Where the account stands, in words, and as a fraction for the bar.
    ///
    /// An achievement the account has never touched is not in its list at all, so "not started"
    /// is told apart from "progress could not be read" by whether the list was read.
    /// </summary>
    public static (string Text, double Fraction) State(
        AccountAchievement? account, bool known, IReadOnlyList<AchievementTier>? tiers,
        bool requiresUnlock = false)
    {
        if (IsLocked(requiresUnlock, account, known))
            return (L.T("Locked: this account has not unlocked it yet."), 0);

        if (account is { Done: true })
            return (account.Repeated > 0 ? L.F("Done · repeated {0:N0} times", account.Repeated) : L.T("Done"), 1);

        if (account is { Max: > 0 })
        {
            var tracked = new Tracked(account.Id, account.Current, account.Max, false);

            return ($"{AchievementProgress.ProgressText(tracked)} · {AchievementProgress.RemainingText(tracked)}",
                tracked.Fraction);
        }

        if (!known) return (L.T("Progress needs an API key with the 'progression' permission."), 0);

        var first = tiers?.FirstOrDefault()?.Count ?? 0;

        return (first > 1 ? L.F("Not started · 0 of {0:N0}", first) : L.T("Not started"), 0);
    }

    /// <summary>
    /// Whether an achievement is still locked for the account. Only those flagged
    /// <c>RequiresUnlock</c> can be; the account's list leaves a locked one out, and says
    /// <c>unlocked: true</c> of one it has. An entry without the field is unlocked, as the API's
    /// documentation says. Not knowing the progress, nothing is called locked.
    /// </summary>
    public static bool IsLocked(bool requiresUnlock, AccountAchievement? account, bool known) =>
        known && requiresUnlock && (account is null || account.Unlocked == false);

    public static bool RequiresUnlock(Achievement? detail) =>
        detail?.Flags?.Contains("RequiresUnlock", StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>
    /// The ladder of tiers, each marked reached once the count passes it. The account's count is
    /// the running total across tiers, which is what makes the comparison direct.
    /// </summary>
    public static IReadOnlyList<GoalLine> Tiers(IReadOnlyList<AchievementTier>? tiers, AccountAchievement? account) =>
        (tiers ?? [])
        .Select(tier => new GoalLine(
            tier.Points > 0 ? L.F("{0:N0} · +{1} AP", tier.Count, tier.Points) : tier.Count.ToString("N0"),
            account is { Done: true } || (account?.Current ?? 0) >= tier.Count))
        .ToList();

    /// <summary>
    /// The count a goal on Today is measured against: the whole achievement, its last tier, since
    /// the goal is to finish it. The account's own target, which is only the tier being worked
    /// on, serves when the tiers could not be read. At least one, so a bar can always be drawn.
    /// </summary>
    public static (int Done, int Total) Measure(AccountAchievement? account, IReadOnlyList<AchievementTier>? tiers)
    {
        var total = tiers?.LastOrDefault()?.Count ?? (account is { Max: > 0 } ? account.Max : 1);
        total = Math.Max(1, total);

        if (account is { Done: true }) return (total, total);

        return (Math.Clamp(account?.Current ?? 0, 0, total), total);
    }

    /// <summary>
    /// Everything that has to come first, all the way down, in an order it can be done in: each
    /// achievement after the ones it needs. The API names only the direct prerequisites, so the
    /// chain is the walk through theirs.
    ///
    /// The ones open now — not done, with all they need done — say "next", with how far along
    /// they are once started. Without the progress nothing is marked, since nothing is known.
    /// </summary>
    /// <param name="root">The achievement itself, never a step of its own chain.</param>
    /// <param name="first">The achievement's own prerequisites, in the API's order.</param>
    /// <param name="known">What was read of the chain; one missing there ends its branch.</param>
    public static IReadOnlyList<GoalLine> Chain(
        int root,
        IReadOnlyList<int>? first,
        IReadOnlyDictionary<int, Achievement> known,
        IReadOnlyDictionary<int, AccountAchievement>? progress)
    {
        if (first is not { Count: > 0 }) return [];

        var order = new List<int>();
        var seen = new HashSet<int> { root };

        // Depth first, each added once all it needs is: the order the game allows.
        void Visit(int id)
        {
            if (!seen.Add(id)) return;

            foreach (var need in known.GetValueOrDefault(id)?.Prerequisites ?? []) Visit(need);

            order.Add(id);
        }

        foreach (var id in first) Visit(id);

        bool IsDone(int id) => progress?.GetValueOrDefault(id)?.Done == true;

        return order.Select(id =>
        {
            var done = IsDone(id);
            string? note = null;

            if (progress is not null && !done
                && IsLocked(RequiresUnlock(known.GetValueOrDefault(id)), progress.GetValueOrDefault(id), true))
            {
                note = L.T("locked");
            }
            else if (progress is not null && !done
                && (known.GetValueOrDefault(id)?.Prerequisites ?? []).All(IsDone))
            {
                note = progress.GetValueOrDefault(id) is { Max: > 0, Current: > 0 } started
                    ? L.F("next · {0}", AchievementProgress.ProgressText(
                        new Tracked(id, started.Current, started.Max, false)))
                    : L.T("next");
            }

            return new GoalLine(
                known.GetValueOrDefault(id)?.Name ?? L.F("Achievement {0}", id),
                done, $"achievement?id={id}", Note: note);
        }).ToList();
    }
}

/// <summary>
/// Any achievement, opened as a goal: the API's account of it, what the account has done of it,
/// and what the wiki says about doing it.
///
/// The closest-to-finishing list only ever reaches what has been started. This is the other way
/// in: search every achievement by name (<see cref="AchievementCatalogue"/>), open one, and pin it
/// to Today.
/// </summary>
public sealed class AchievementGuideService(
    Gw2Client client, OfflineReader offline, ItemLookup items, AchievementCatalogue catalogue)
{
    /// <summary>
    /// How long one read of the account's progress serves the search. A search runs on every
    /// keystroke, and the progress does not change between two of them.
    /// </summary>
    private static readonly TimeSpan ProgressFresh = TimeSpan.FromMinutes(2);

    private (Dictionary<int, AccountAchievement>? Progress, DateTimeOffset At) _progress;

    /// <summary>
    /// The account's progress by achievement, or null when it cannot be read: no key, a key
    /// without "progression", or no connection and nothing kept.
    /// </summary>
    public async Task<Dictionary<int, AccountAchievement>?> ProgressAsync(
        bool fresh = false, CancellationToken ct = default)
    {
        if (!fresh && _progress.Progress is { } held && DateTimeOffset.UtcNow - _progress.At < ProgressFresh)
            return held;

        try
        {
            var read = await offline.ReadAsync(
                "account/achievements", Gw2JsonContext.Default.ListAccountAchievement,
                client.GetAccountAchievementsAsync, ct);

            var progress = read.Value.ToDictionary(achievement => achievement.Id);
            _progress = (progress, DateTimeOffset.UtcNow);

            return progress;
        }
        catch (Gw2ApiException)
        {
            return null;
        }
    }

    /// <summary>
    /// The panel's groups and categories, each saying how many of its achievements are done.
    /// Without the progress — no permission, no connection and nothing kept — each says how many
    /// it holds.
    /// </summary>
    public async Task<IReadOnlyList<CategoryGroup>> BrowseAsync(
        IReadOnlyList<PanelGroup> panel, CancellationToken ct = default)
    {
        var progress = panel.Count == 0 ? null : await ProgressAsync(ct: ct);

        return [.. panel.Select(group => new CategoryGroup(
            group.Name,
            [.. group.Categories.Select(category =>
            {
                var total = category.Entries.Count;
                var done = progress is null
                    ? 0
                    : category.Entries.Count(entry => progress.GetValueOrDefault(entry.Id)?.Done == true);

                var under = progress is null
                    ? total == 1 ? L.T("1 achievement") : L.F("{0:N0} achievements", total)
                    : L.F("{0:N0} of {1:N0} done", done, total);

                return new CategoryRow(category.Id, category.Name, category.Icon, under,
                    progress is not null && done == total);
            })]))];
    }

    /// <summary>Achievements matching a name, each with how far along it is.</summary>
    /// <param name="withCategory">
    /// Say which heading each sits under. A search wants it; a category's own page already says.
    /// </param>
    public async Task<IReadOnlyList<FoundAchievement>> FindAsync(
        IReadOnlyList<AchievementEntry> found, CancellationToken ct = default, bool withCategory = true)
    {
        var progress = found.Count == 0 ? null : await ProgressAsync(ct: ct);

        return found.Select(entry =>
        {
            var account = progress?.GetValueOrDefault(entry.Id);

            var state = account switch
            {
                { Done: true } => L.T("done"),
                { Max: > 0, Current: > 0 } => AchievementProgress.ProgressText(
                    new Tracked(account.Id, account.Current, account.Max, false)),
                _ when progress is null => null,
                _ => L.T("not started")
            };

            var under = !withCategory ? state ?? string.Empty
                : state is null ? entry.Category
                : $"{entry.Category} · {state}";

            return new FoundAchievement(entry.Id, entry.Name, under, entry.Icon, account?.Done == true);
        }).ToList();
    }

    /// <summary>One achievement, opened. Null when the API does not know the id.</summary>
    public async Task<AchievementGuide?> GetAsync(int id, CancellationToken ct = default)
    {
        var detail = (await client.GetAchievementsAsync([id], ct)).FirstOrDefault();
        if (detail is null) return null;

        var progress = await ProgressAsync(fresh: true, ct: ct);
        var account = progress?.GetValueOrDefault(id);
        var (state, fraction) = AchievementGuides.State(
            account, progress is not null, detail.Tiers, AchievementGuides.RequiresUnlock(detail));

        var entry = catalogue.Entry(id);

        return new AchievementGuide(
            detail.Id,
            detail.Name,
            await EnglishNameAsync(detail, entry, ct),
            detail.Icon ?? entry?.Icon,
            entry?.Category,
            Prose.Clean(detail.Description),
            Prose.Clean(AchievementProgress.Requirement(
                detail.Requirement, account?.Max ?? detail.Tiers?.FirstOrDefault()?.Count ?? 0)),
            Prose.Clean(detail.LockedText),
            state,
            fraction,
            account?.Done == true,
            AchievementGuides.Tiers(detail.Tiers, account),
            await RewardsAsync(detail.Rewards, ct),
            await PrerequisitesAsync(detail, progress, ct),
            detail.Bits is { Count: > 0 },
            account?.Current ?? 0);
    }

    /// <summary>
    /// The pinned achievements as Today's rows. One request for their tiers, which an achievement
    /// not started needs for its target; the progress is the same read as everywhere else.
    /// </summary>
    public async Task<IReadOnlyList<TodayRow>> GoalRowsAsync(
        IReadOnlyList<AchievementGoal> goals, CancellationToken ct = default)
    {
        var progress = await ProgressAsync(fresh: true, ct: ct);

        Dictionary<int, Achievement> details;
        try
        {
            details = (await client.GetAchievementsAsync(goals.Select(goal => goal.AchievementId), ct))
                .ToDictionary(achievement => achievement.Id);
        }
        catch (Gw2ApiException)
        {
            // Offline: the progress is kept, the tiers are not. The account's own target serves.
            details = [];
        }

        return goals.Select(goal =>
        {
            var account = progress?.GetValueOrDefault(goal.AchievementId);
            var detail = details.GetValueOrDefault(goal.AchievementId);
            var (done, total) = AchievementGuides.Measure(account, detail?.Tiers);

            var caption = progress is null
                ? L.T("needs the 'progression' permission")
                : account switch
                {
                    { Done: true } => L.T("Done — unpin it on its page"),
                    { Current: > 0 } => AchievementProgress.RemainingText(
                        new Tracked(goal.AchievementId, done, total, false)),
                    _ => L.T("not started yet")
                };

            return new TodayRow(detail?.Name ?? goal.Name, done, total, caption,
                Route: $"achievement?id={goal.AchievementId}");
        }).ToList();
    }

    /// <summary>
    /// The name the wiki files it under. The catalogue has it when a search has read it; otherwise
    /// one request in English, which on an English phone is the name already in hand.
    /// </summary>
    private async Task<string> EnglishNameAsync(Achievement detail, AchievementEntry? entry, CancellationToken ct)
    {
        if (client.Language == Gw2Language.English) return detail.Name;
        if (entry?.EnglishName is { Length: > 0 } known) return known;

        try
        {
            return (await client.GetEnglishAchievementsAsync([detail.Id], ct)).FirstOrDefault()?.Name ?? detail.Name;
        }
        catch (Gw2ApiException)
        {
            return detail.Name;
        }
    }

    private async Task<IReadOnlyList<GoalLine>> RewardsAsync(
        IReadOnlyList<AchievementReward>? rewards, CancellationToken ct)
    {
        if (rewards is not { Count: > 0 }) return [];

        var itemIds = rewards.Where(reward => reward.Type == "Item" && reward.Id is not null)
            .Select(reward => reward.Id!.Value).Distinct().ToList();
        var titleIds = rewards.Where(reward => reward.Type == "Title" && reward.Id is not null)
            .Select(reward => reward.Id!.Value).Distinct().ToList();

        var named = new Dictionary<int, Item>();
        var titles = new Dictionary<int, string?>();

        try
        {
            if (itemIds.Count > 0) named = await items.ResolveAsync(itemIds, ct);
            if (titleIds.Count > 0)
                titles = (await client.GetUnlockItemsAsync("titles", titleIds, ct))
                    .ToDictionary(title => title.Id, title => title.Name);
        }
        catch (Gw2ApiException)
        {
            // Unnamed rewards still say what kind they are; see below.
        }

        var lines = new List<GoalLine>();

        foreach (var reward in rewards)
        {
            switch (reward.Type)
            {
                case "Coins" when reward.Count is > 0:
                    lines.Add(new GoalLine(Coin.Format(reward.Count.Value), false));
                    break;

                case "Item" when reward.Id is { } itemId:
                    var item = named.GetValueOrDefault(itemId);
                    var name = item?.Name ?? L.F("item {0}", itemId);
                    lines.Add(new GoalLine(
                        reward.Count is > 1 ? $"{reward.Count} × {name}" : name, false,
                        $"item?id={itemId}", item?.Icon));
                    break;

                case "Mastery":
                    lines.Add(new GoalLine(L.F("Mastery point · {0}", Masteries.PointsRegion(reward.Region)), false));
                    break;

                case "Title" when reward.Id is { } titleId:
                    lines.Add(new GoalLine(L.F("Title: {0}", titles.GetValueOrDefault(titleId) ?? $"#{titleId}"), false));
                    break;
            }
        }

        return lines;
    }

    /// <summary>
    /// The deepest chains in the game run nine long; this leaves room and still stops a loop in
    /// the data from reading forever.
    /// </summary>
    private const int ChainLimit = 60;

    /// <summary>
    /// The chain read one level at a time, each level one request. A level that cannot be read
    /// ends the walk there; what was read is still shown.
    /// </summary>
    private async Task<IReadOnlyList<GoalLine>> PrerequisitesAsync(
        Achievement detail, Dictionary<int, AccountAchievement>? progress, CancellationToken ct)
    {
        if (detail.Prerequisites is not { Count: > 0 } first) return [];

        var known = new Dictionary<int, Achievement> { [detail.Id] = detail };
        var level = first.Distinct().ToList();

        while (level.Count > 0 && known.Count < ChainLimit)
        {
            try
            {
                foreach (var read in await client.GetAchievementsAsync(level, ct)) known[read.Id] = read;
            }
            catch (Gw2ApiException)
            {
                break;
            }

            level = level
                .SelectMany(id => known.GetValueOrDefault(id)?.Prerequisites ?? [])
                .Where(id => !known.ContainsKey(id))
                .Distinct()
                .Take(ChainLimit - known.Count)
                .ToList();
        }

        return AchievementGuides.Chain(detail.Id, first, known, progress);
    }
}
