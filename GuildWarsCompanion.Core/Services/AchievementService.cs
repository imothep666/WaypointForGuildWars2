using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>One achievement, ready to show.</summary>
public sealed record AchievementRow(
    int Id,
    string Name,
    string? Requirement,
    string ProgressText,
    string RemainingText,
    string PointsText,
    double Fraction,
    bool HasChecklist = false)
{
    public bool HasPoints => PointsText.Length > 0;
    public bool HasRequirement => !string.IsNullOrWhiteSpace(Requirement);

    /// <summary>
    /// Collections name what they are made of; their guide leads on to the checklist, and the
    /// row says so.
    /// </summary>
    public string ChecklistHint => HasChecklist ? L.T("has a checklist") : string.Empty;
}

/// <summary>What the screen shows, and what it is a slice of.</summary>
public sealed record AchievementView(
    IReadOnlyList<AchievementRow> Rows, string Summary, bool HasAny);

/// <summary>An id resolved to what it is called and what it looks like.</summary>
internal sealed record Named(int Id, string Name, string? Icon);

/// <summary>One entry of a collection, named and ticked.</summary>
public sealed record CollectionRow(
    string Name, string Kind, bool Done, bool ShowKind, string? IconUrl = null,
    int? ItemId = null, int Index = -1, string? How = null, Unlock? Unlock = null)
{
    /// <summary>An item some achievement gives: that achievement opens from the row.</summary>
    public bool HasUnlock => Unlock is not null;

    /// <summary>
    /// Not ticked here, but the achievement that gives it is done, so it was received. The
    /// Wizard's Gobbler collection ticks only after a visit to Lion's Arch; this is what it
    /// will say then.
    /// </summary>
    public bool Received => !Done && Unlock is { Done: true };

    public bool HasIcon => !string.IsNullOrWhiteSpace(IconUrl);

    /// <summary>Where the wiki says it comes from, once that has been read.</summary>
    public bool HasHow => !string.IsNullOrWhiteSpace(How);

    /// <summary>
    /// Items have a page in the app — what it is, where yours are, what it crafts into.
    /// Skins, miniatures and map steps have none of that, so those go straight to the wiki,
    /// which is the only place the answer exists.
    /// </summary>
    public bool HasItemPage => ItemId is not null;

    /// <summary>The wiki in the language the name came in, which is the phone's.</summary>
    public string WikiUrl => Wiki.UrlFor(
        ItemId is null && Kind == "Step" ? Wiki.SearchTerm(Name) : Name, Gw2Language.Current);

    /// <summary>Quiet once held; brass while it is still something to go and get.</summary>
    public Color EdgeColor => Done || Received ? Theme.Banked : Theme.Brass;

    public string StatusText => Done ? L.T("have it") : Received ? L.T("received") : L.T("still needed");

    /// <summary>
    /// Most collections are one kind throughout, where "Item" under all fifty rows says
    /// nothing. It earns its place only where skins, miniatures and items are mixed.
    /// </summary>
    public string KindText => ShowKind ? KindName(Kind) : string.Empty;

    /// <summary>
    /// The kind in the phone's language. <see cref="Kind"/> itself stays English, because
    /// <see cref="WikiUrl"/> asks it whether this is a step.
    /// </summary>
    public static string KindName(string kind) => kind switch
    {
        "Skin" => L.T("Skin"),
        "Item" => L.T("Item"),
        "Miniature" => L.T("Miniature"),
        "Step" => L.T("Step"),
        _ => kind
    };
}

/// <summary>The achievement that gives a collection's entry, and how far along it is.</summary>
public sealed record Unlock(int AchievementId, string Text, bool Done)
{
    public string Route => $"achievement?id={AchievementId}";
}

/// <summary>
/// Which entries of a collection some achievement gives. Pure, so it is tested on its own.
/// </summary>
public static class CollectionUnlocks
{
    /// <summary>
    /// The giving achievement for each entry that is an item some achievement rewards, by the
    /// entry's index. The collection itself never counts: it may reward one of its own entries.
    /// </summary>
    /// <param name="progress">The account's; null when it could not be read.</param>
    public static IReadOnlyDictionary<int, Unlock> Find(
        int collectionId,
        IEnumerable<(int Index, int ItemId)> entries,
        IReadOnlyDictionary<int, AchievementEntry> rewarding,
        IReadOnlyDictionary<int, AccountAchievement>? progress)
    {
        var found = new Dictionary<int, Unlock>();

        foreach (var (index, itemId) in entries)
        {
            if (!rewarding.TryGetValue(itemId, out var giver) || giver.Id == collectionId) continue;

            var account = progress?.GetValueOrDefault(giver.Id);

            var state = account switch
            {
                { Done: true } => L.T("done"),
                { Max: > 0, Current: > 0 } => AchievementProgress.ProgressText(
                    new Tracked(account.Id, account.Current, account.Max, false)),
                _ when progress is null => null,
                _ => L.T("not started")
            };

            var text = state is null
                ? L.F("Reward for {0}", giver.Name)
                : L.F("Reward for {0} · {1}", giver.Name, state);

            found[index] = new Unlock(giver.Id, text, account?.Done == true);
        }

        return found;
    }
}

/// <summary>A collection achievement, opened.</summary>
public sealed record CollectionView(
    string Name, string? Requirement, string Summary, IReadOnlyList<CollectionRow> Rows, string Note);

/// <summary>
/// The achievements nearest to finishing.
///
/// An account has touched thousands and there are over eight thousand in the game, so the
/// order of operations is what makes this affordable: rank on the account's own numbers, which
/// arrive in one request and carry no names, then fetch names for the two dozen being shown.
/// Doing it the other way round would mean forty requests to answer one screen.
/// </summary>
public sealed class AchievementService(
    Gw2Client client, OfflineReader offline, ItemLookup items, AchievementWiki wiki,
    AchievementCatalogue catalogue)
{
    /// <summary>
    /// For each item entry of a collection that some achievement gives, that achievement and how
    /// far along it is. Slower than the list the first time on a phone, which reads every
    /// achievement once to know what gives what, so the rows gain it afterwards.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, Unlock>> UnlocksAsync(
        int id, IEnumerable<CollectionRow> rows, CancellationToken ct = default)
    {
        var entries = rows
            .Where(row => row.ItemId is not null && row.Index >= 0)
            .Select(row => (row.Index, row.ItemId!.Value))
            .ToList();

        if (entries.Count == 0) return new Dictionary<int, Unlock>();

        var rewarding = await catalogue.RewardingAsync(ct);
        if (rewarding.Count == 0) return new Dictionary<int, Unlock>();

        Dictionary<int, AccountAchievement>? progress;
        try
        {
            progress = (await offline.ReadAsync(
                    "account/achievements", Gw2JsonContext.Default.ListAccountAchievement,
                    client.GetAccountAchievementsAsync, ct))
                .Value.ToDictionary(achievement => achievement.Id);
        }
        catch (Gw2ApiException)
        {
            progress = null;
        }

        return CollectionUnlocks.Find(id, entries, rewarding, progress);
    }

    /// <summary>
    /// Enough to scroll, few enough to read. Also one bulk request, since the id ceiling is
    /// two hundred.
    /// </summary>
    private const int Show = 25;

    public async Task<AchievementView> GetAsync(CancellationToken ct = default)
    {
        var account = await offline.ReadAsync(
            "account/achievements", Gw2JsonContext.Default.ListAccountAchievement,
            client.GetAccountAchievementsAsync, ct);

        var tracked = account.Value
            .Select(a => new Tracked(a.Id, a.Current, a.Max, a.Done))
            .ToList();

        var closest = AchievementProgress.Closest(tracked, Show);

        if (closest.Count == 0)
            return new AchievementView([], NothingInFlight(tracked), false);

        var details = (await client.GetAchievementsAsync(closest.Select(a => a.Id), ct))
            .ToDictionary(a => a.Id);

        var rows = closest
            .Select(a => Describe(a, details.GetValueOrDefault(a.Id)))
            .ToList();

        return new AchievementView(rows, Summarise(tracked, closest.Count), true);
    }

    private static AchievementRow Describe(Tracked tracked, Achievement? detail)
    {
        var points = AchievementProgress.PointsForTier(
            detail?.Tiers?.Select(tier => (tier.Count, tier.Points)), tracked.Max);

        return new AchievementRow(
            tracked.Id,
            detail?.Name ?? L.F("Achievement {0}", tracked.Id),
            // The instruction, with this tier's number in it — the API leaves a gap there.
            Prose.Clean(AchievementProgress.Requirement(detail?.Requirement, tracked.Max)),
            AchievementProgress.ProgressText(tracked),
            AchievementProgress.RemainingText(tracked),
            points is > 0 ? L.F("+{0} AP", points) : string.Empty,
            tracked.Fraction,
            detail?.Bits is { Count: > 0 });
    }

    /// <summary>
    /// One achievement's checklist: every entry, named, with what is still wanted first.
    ///
    /// The account reports which entries are done as indices into the achievement's own bit
    /// array, so the two have to be read together — see <see cref="Collection"/>. Entries come
    /// as items, skins, miniatures or plain text, and each kind names itself differently.
    /// </summary>
    public async Task<CollectionView?> GetCollectionAsync(int id, CancellationToken ct = default)
    {
        var detail = (await client.GetAchievementsAsync([id], ct)).FirstOrDefault();
        var bits = detail?.Bits;

        if (detail is null || bits is null || bits.Count == 0) return null;

        var account = (await offline.ReadAsync(
                "account/achievements", Gw2JsonContext.Default.ListAccountAchievement,
                client.GetAccountAchievementsAsync, ct))
            .Value.FirstOrDefault(a => a.Id == id);

        var names = await NameBitsAsync(bits, ct);

        var mixed = bits.Select(bit => bit.Type).Distinct().Count() > 1;

        // Blank entries are dropped only after the account's indices have been matched
        // against the full array, since those indices count the blanks too.
        var entries = Collection.Checklist(bits.Count, Collection.Completed(account, bits.Count))
            .Where(entry => !IsBlank(bits[entry.Index]))
            .ToList();

        var rows = entries
            .Select(entry => ShowEntry(bits[entry.Index], names, entry.Done, mixed) with { Index = entry.Index })
            .ToList();

        return new CollectionView(
            detail.Name,
            Prose.Clean(AchievementProgress.Requirement(
                detail.Requirement, account?.Max ?? entries.Count)),
            Collection.Summarise(entries),
            rows,
            L.T("Still needed first. Under each name, where it comes from: the game's own words, or " +
                "the wiki's in English where the game says nothing. Tap an item for its page, anything " +
                "else for the wiki."));
    }

    /// <summary>
    /// Where each entry of a collection comes from, by its position in the achievement's bit
    /// array, as the wiki's collection table says. Empty when the wiki has no table, or no
    /// connection and nothing kept.
    ///
    /// The wiki writes in English and the phone may not, so the entries are named again in
    /// English — items, skins and miniatures from their own endpoints, steps from the English
    /// achievement — and matched by name, never by position: the wiki's table is in its editors'
    /// order, which only usually is the game's.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, string>> HowToGetAsync(int id, CancellationToken ct = default)
    {
        Achievement? english;
        try
        {
            english = (await client.GetEnglishAchievementsAsync([id], ct)).FirstOrDefault();
        }
        catch (Gw2ApiException)
        {
            return new Dictionary<int, string>();
        }

        if (english?.Bits is not { Count: > 0 } bits) return new Dictionary<int, string>();

        if (await wiki.GetAsync(id, english.Name, ct) is not { Entries: { Count: > 0 } entries })
            return new Dictionary<int, string>();

        var how = new Dictionary<string, string>();
        foreach (var entry in entries)
            if (entry.How is { Length: > 0 } text)
                how.TryAdd(AchievementWiki.MatchKey(entry.Name), text);

        if (how.Count == 0) return new Dictionary<int, string>();

        var names = await EnglishBitNamesAsync(bits, ct);
        var found = new Dictionary<int, string>();

        for (var index = 0; index < bits.Count; index++)
        {
            var bit = bits[index];
            var name = bit.Id is { } bitId
                ? names.GetValueOrDefault((bit.Type ?? string.Empty, bitId))
                : bit.Text is { Length: > 0 } text ? text : null;

            if (name is not null && how.TryGetValue(AchievementWiki.MatchKey(name), out var source))
                found[index] = source;
        }

        return found;
    }

    /// <summary>The English names of a collection's items, skins and miniatures.</summary>
    private async Task<Dictionary<(string, int), string>> EnglishBitNamesAsync(
        IReadOnlyList<AchievementBit> bits, CancellationToken ct)
    {
        var names = new Dictionary<(string, int), string>();

        List<int> Ids(string type) => bits.Where(b => b.Type == type && b.Id is not null)
            .Select(b => b.Id!.Value).Distinct().ToList();

        try
        {
            if (Ids("Item") is { Count: > 0 } itemIds)
                foreach (var item in await client.GetEnglishItemsAsync(itemIds, ct))
                    names[("Item", item.Id)] = item.Name;

            if (Ids("Skin") is { Count: > 0 } skinIds)
                foreach (var skin in await client.GetSkinsAsync(skinIds, ct, Gw2Language.English))
                    names[("Skin", skin.Id)] = skin.Name;

            if (Ids("Minipet") is { Count: > 0 } miniIds)
                foreach (var mini in await client.GetMinisAsync(miniIds, ct, Gw2Language.English))
                    names[("Minipet", mini.Id)] = mini.Name;
        }
        catch (Gw2ApiException)
        {
            // What was named before the failure still matches.
        }

        return names;
    }

    /// <summary>
    /// A placeholder the game does not list: no text and nothing to look up. Maguuma Explorer
    /// has three, which is exactly why its 170 entries only ask for 167.
    /// </summary>
    private static bool IsBlank(AchievementBit bit) =>
        bit.Id is null && string.IsNullOrWhiteSpace(bit.Text);

    private static CollectionRow ShowEntry(
        AchievementBit bit, IReadOnlyDictionary<(string, int), Named> names, bool done,
        bool showKind)
    {
        var kind = bit.Type switch
        {
            "Skin" => "Skin",
            "Item" => "Item",
            "Minipet" => "Miniature",
            _ => "Step"
        };

        var found = bit.Id is { } bitId
            ? names.GetValueOrDefault((bit.Type ?? string.Empty, bitId))
            : null;

        var text = bit.Text is { Length: > 0 } written ? written.Trim() : null;

        // An item, skin or miniature with text carries the game's own word on where it comes
        // from — "Gathered from jade shards around Lake Doric" — in the phone's language. The
        // thing's name is the row; that is the line under it. Only a plain step is its text.
        var name = found?.Name
                   ?? (bit.Id is null ? text : null)
                   ?? (bit.Id is { } id ? $"{CollectionRow.KindName(kind)} {id}" : CollectionRow.KindName(kind));

        var how = text is not null && text != name ? text : null;

        return new CollectionRow(
            name, kind, done, showKind, found?.Icon,
            // Only real items have a page to open; a skin id would open the wrong one.
            bit.Type == "Item" ? bit.Id : null,
            How: how);
    }

    /// <summary>
    /// Resolves each kind of entry from its own endpoint — skins, miniatures and items are
    /// three different id spaces that happen to share an array.
    /// </summary>
    private async Task<Dictionary<(string, int), Named>> NameBitsAsync(
        IReadOnlyList<AchievementBit> bits, CancellationToken ct)
    {
        var names = new Dictionary<(string, int), Named>();

        async Task ResolveAsync(string type, Func<IEnumerable<int>, Task<IEnumerable<Named>>> fetch)
        {
            var ids = bits.Where(b => b.Type == type && b.Id is not null)
                .Select(b => b.Id!.Value).Distinct().ToList();

            if (ids.Count == 0) return;

            try
            {
                foreach (var found in await fetch(ids))
                    names[(type, found.Id)] = found;
            }
            catch (Gw2ApiException)
            {
                // The entry falls back to "Skin 208", which is still a checklist line.
            }
        }

        await ResolveAsync("Skin", async ids => (await client.GetSkinsAsync(ids, ct))
            .Select(skin => new Named(skin.Id, skin.Name, skin.Icon)));

        await ResolveAsync("Minipet", async ids => (await client.GetMinisAsync(ids, ct))
            .Select(mini => new Named(mini.Id, mini.Name, mini.Icon)));

        await ResolveAsync("Item", async ids => (await items.ResolveAsync(ids.ToList(), ct))
            .Select(pair => new Named(pair.Key, pair.Value.Name, pair.Value.Icon)));

        return names;
    }

    private static string Summarise(IReadOnlyList<Tracked> tracked, int shown)
    {
        var started = tracked.Count(a => !a.Done && a.Max > 0 && a.Current > 0 && a.Current < a.Max);
        var done = tracked.Count(a => a.Done);

        return L.F("{0} nearest of {1:N0} in progress · {2:N0} finished", shown, started, done);
    }

    /// <summary>
    /// Nothing in flight is two different situations, and the difference is worth saying.
    /// </summary>
    private static string NothingInFlight(IReadOnlyList<Tracked> tracked) =>
        tracked.Count == 0
            ? L.T("The API reports no achievement progress for this account.")
            : L.F("Nothing part-finished. All {0:N0} you have touched are done.", tracked.Count(a => a.Done));
}
