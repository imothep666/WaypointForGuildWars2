using System.Globalization;
using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>
/// One of the account's bigger unlocks: a mount, or a legendary the app has a guide for.
/// </summary>
/// <param name="Unlocked">Null when the key cannot say.</param>
/// <param name="Hint">How to get it, for one without a guide of its own; shown only while locked.</param>
/// <param name="GuideKey">The unlock guide that walks the way to it, if the app has one.</param>
public sealed record KeyUnlock(string Name, bool? Unlocked, string? Hint = null, string? GuideKey = null)
{
    public string Status => Unlocked switch
    {
        true => L.T("unlocked"),
        false when GuideKey is not null => L.T("the way there"),
        _ => ""
    };

    public bool HasHint => Unlocked != true && Hint is not null;

    /// <summary>Whether a tap leads anywhere. Also once unlocked: the guide then reads as a recap.</summary>
    public bool HasGuide => GuideKey is not null;

    /// <summary>Brass for what is still to get; quiet for what is in, as the home instance does.</summary>
    public Color EdgeColor => Unlocked == true ? Theme.Banked : Theme.Brass;
}

/// <summary>A heading on the account page, its count, and the unlocks under it.</summary>
public sealed record KeyUnlockGroup(string Heading, string Summary, IReadOnlyList<KeyUnlock> Rows);

/// <summary>
/// The mounts and the guided legendaries, read against what the account has.
///
/// Mounts in the order the game hands them out, so the list reads as the road an account
/// travels. The legendaries are only those with a guide: the point of listing them here is the
/// way to them, and a legendary without one is a line in the armory, not a goal this page can help with.
///
/// Pure, so the reading can be tested without a key.
/// </summary>
public static class KeyUnlocks
{
    private sealed record Mount(string Type, string Name, string? Hint, string? Guide);

    private static IReadOnlyList<Mount> Mounts =>
    [
        new("raptor", L.T("Raptor"), L.T("Buy any expansion and reach level 10."), null),
        new("springer", L.T("Springer"),
            L.T("Path of Fire: the heart at Highjump Ranch in the Desert Highlands, then 50 Trade Contracts and 1 gold."), null),
        new("skimmer", L.T("Skimmer"),
            L.T("Path of Fire: the heart at Skimmer Ranch in the Elon Riverlands, then 50 Trade Contracts and 4 gold."), null),
        new("jackal", L.T("Jackal"),
            L.T("Path of Fire: the heart at the Djinn Enclave in the Desolation, then 200 Trade Contracts and 20 gold."), null),
        new("griffon", L.T("Griffon"), null, "griffon"),
        new("roller_beetle", L.T("Roller Beetle"),
            L.T("Season 4, Long Live the Lich: talk to Gorrik in the Allied Encampment, Domain of Kourna, then finish Beetle Juice."), null),
        new("warclaw", L.T("Warclaw"), L.T("With Path of Fire, enter any World versus World map."), null),
        new("skyscale", L.T("Skyscale"), null, "skyscale"),
        new("turtle", L.T("Siege Turtle"), null, "turtle")
    ];

    /// <summary>The legendaries with a guide, by the guide that knows their item.</summary>
    private static IReadOnlyList<UnlockGuide> Legendaries => [UnlockGuides.Vision, UnlockGuides.Aurora];

    /// <summary>The skin the Fishing Skiff item unlocks, and the only way to the skiff itself (wiki, Skiff).</summary>
    public const int FishingSkiff = 410;

    /// <summary>Mastery tracks, /v2/masteries: Gliding (Heart of Thorns), Jade Bots (End of Dragons).</summary>
    public const int GlidingTrack = 8, JadeBotTrack = 33;

    /// <summary>"Journal: The Scenic Route Completed", the End of Dragons chapter that hands out the jade bot.</summary>
    public const int ScenicRoute = 6323;

    /// <param name="mounts">The account's mount types; null when the key cannot read them.</param>
    /// <param name="armory">The item ids in the legendary armory; null when the key cannot read it.</param>
    /// <param name="masteries">The account's mastery tracks, trained or not; null when unreadable.</param>
    /// <param name="skiffs">The account's skiff skins; null when unreadable.</param>
    /// <param name="achievements">The account's achievements by id; null when unreadable.</param>
    public static IReadOnlyList<KeyUnlockGroup> Read(
        IReadOnlyCollection<string>? mounts, IReadOnlyCollection<int>? armory,
        IReadOnlyCollection<AccountMastery>? masteries = null, IReadOnlyCollection<int>? skiffs = null,
        IReadOnlyDictionary<int, AccountAchievement>? achievements = null)
    {
        var owned = mounts?.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var mountRows = Mounts
            .Select(mount => new KeyUnlock(mount.Name, owned?.Contains(mount.Type), mount.Hint, mount.Guide))
            .ToList();

        var featureRows = new List<KeyUnlock>
        {
            // Gliding needs its first level trained; the track alone is not yet a glider.
            new(L.T("Gliding"),
                masteries?.Any(track => track.Id == GlidingTrack && track.Level is not null),
                L.T("Heart of Thorns: finish the story chapter Torn from the Sky, then train Glider Basics.")),
            new(L.T("Skiff"), skiffs?.Contains(FishingSkiff),
                L.T("End of Dragons: the temple heart in north-western Seitung Province, then the Fishing Skiff " +
                    "from its vendor for 700 karma and 2 Writs of Seitung Province.")),
            new(L.T("Jade Bot"), JadeBot(masteries, achievements),
                L.T("End of Dragons: finish the fifth story chapter, The Scenic Route."))
        };

        var legendaryRows = Legendaries
            .Select(guide => new KeyUnlock(guide.Name, armory?.Contains(guide.LegendaryItem!.Value), null, guide.Key))
            .ToList();

        return
        [
            new KeyUnlockGroup(L.T("Mounts").ToUpper(CultureInfo.CurrentCulture),
                Summary(mountRows, L.T("This key cannot read mounts: it needs the 'unlocks' permission.")),
                mountRows),
            new KeyUnlockGroup(L.T("Expansion features").ToUpper(CultureInfo.CurrentCulture),
                Summary(featureRows, L.T("This key cannot read all of these: it needs 'progression' and 'unlocks'.")),
                featureRows),
            new KeyUnlockGroup(L.T("Legendaries with a guide").ToUpper(CultureInfo.CurrentCulture),
                Summary(legendaryRows,
                    L.T("This key cannot read the legendary armory: it needs 'inventories' and 'unlocks'.")),
                legendaryRows)
        ];
    }

    /// <summary>
    /// The jade bot comes with its mastery line, so the track being listed at all says it is
    /// there, trained or not. The chapter's journal is the second witness, for an account read
    /// another way round.
    /// </summary>
    private static bool? JadeBot(
        IReadOnlyCollection<AccountMastery>? masteries, IReadOnlyDictionary<int, AccountAchievement>? achievements)
    {
        if (masteries?.Any(track => track.Id == JadeBotTrack) == true) return true;
        if (achievements?.TryGetValue(ScenicRoute, out var journal) == true && journal.Done) return true;

        return masteries is null && achievements is null ? null : false;
    }

    private static string Summary(IReadOnlyList<KeyUnlock> rows, string unreadable) =>
        rows.Any(row => row.Unlocked is null)
            ? unreadable
            : L.F("{0} of {1} unlocked", rows.Count(row => row.Unlocked == true), rows.Count);
}
