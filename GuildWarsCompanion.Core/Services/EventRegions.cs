using GuildWarsCompanion.Gw2;

namespace GuildWarsCompanion.Services;

/// <summary>One spot where events take place, in its map's own coordinates.</summary>
/// <param name="Events">What happens there, in English, as v1 names it.</param>
public sealed record EventPlace(double MapX, double MapY, params string[] Events)
{
    /// <summary>What the mark is called: the event, or how many there are.</summary>
    public string Name => Events.Length == 1 ? Say(Events[0]) : L.F("{0} events take place here", Events.Length);

    /// <summary>Which they are, where the name does not say.</summary>
    public string? Hint => Events.Length == 1 ? null : string.Join('\n', Events.Select(Say));

    private static string Say(string english) => L.TIn("event", english);
}

/// <summary>Part of a map whose events an achievement counts.</summary>
/// <param name="Goal">How many it wants. The account's own maximum can be a lower tier's.</param>
/// <param name="Sectors">The named areas that make it up, by their id on the floor endpoint.</param>
/// <param name="Places">Where events take place in it; the first is the camp they are done for.</param>
public sealed record EventRegion(
    int Achievement, int MapId, int Goal, IReadOnlyList<int> Sectors, IReadOnlyList<EventPlace> Places)
{
    /// <summary>The waypoint nearest the camp, out of what is on the map; null when none is.</summary>
    public CompassTarget? Camp(MapInfo map, IReadOnlyList<CompassTarget> marks)
    {
        if (map.MapArea is not { } area || map.ContinentArea is not { } continent) return null;

        var camp = MapSpace.ToContinent(Places[0].MapX, Places[0].MapY, area, continent);

        return marks.Where(mark => mark.Kind == TargetKind.Waypoint)
            .MinBy(mark => Bearing.Distance(camp.X, camp.Y, mark.X, mark.Y));
    }
}

/// <summary>
/// The parts of Dragonfall whose events open its three quartermasters, for the skyscale guide.
///
/// The positions are from <c>/v1/event_details.json</c>, read on 2026-12-22 and baked for the reason
/// <see cref="BossArenas"/> gives: v1 is frozen. Its German names are in Strings.de.resx under
/// "event|...". Left out are the camps' own meta events, whatever v1 gives no radius, and events two
/// hundred metres wide and more, whose centre is nowhere in particular.
///
/// <b>Which areas belong to which part is read off the map, not published.</b> Certain are the
/// three camps: v1's events there name the part they are in, and so do the camps' waypoints. The
/// areas beside them were added because they lie on the same side of the dragon. Gnarlgrove, The
/// Skein, Howling Gate and Umbral Battlegrounds could belong to either neighbour and are in none.
///
/// <b>Nothing says which event is running.</b> No endpoint does, so these are places to look.
/// </summary>
public static class EventRegions
{
    private const int Dragonfall = 1317;

    private const string Cull = "Cull nearby enemies.";
    private const string Ley = "Bonus Event: Defeat the ley-infused champion.";
    private const string Storm = "Defeat the Branded storm elemental and cull the Branded from the area.";
    private const string Pilot = "Rescue the downed charr pilot.";
    private const string Patrol = "Defend the patrol!";
    private const string Skritt = "Stop the skritt!";
    private const string Mender = "Stop the Branded Mender from collecting magic for Kralkatorrik.";

    public static IReadOnlyList<EventRegion> All { get; } =
    [
        // Putting Out Fires, in the Burning Forest: Crystal Bloom Camp, Ember Gate, Virulent
        // Wastes, Scorched Cliffs.
        new(4740, Dragonfall, 10, [1723, 1738, 1726, 1728],
        [
            new(-29077, 19784,
                "Assist the Crystal Bloom in disrupting local Brandstorms.",
                "Protect the engineers while they install ley reflectors in the Burning Forest.",
                Mender,
                "Escort Eternal Embers to the Olmakhan camp."),
            new(-34393, 14794, Ley),
            new(-15118, 16391, Ley),
            new(-20259, 14773, Cull),
            new(-25713, 28722, Cull),
            new(-15104, 21227, Storm),
            new(-23329, 20929, "Defeat the champion abyssal."),
            new(-10428, 10658, "Defend allies as they construct a Brandstorm disruptor."),
            new(-28274, 7777, "Defend the bridge."),
            new(-10338, 18590, Patrol),
            new(-19164, 28103, Pilot)
        ]),

        // Life in the Underworld: Olmakhan Camp, Necrotic Coast, Sky's Reach, Grenth's Teeth,
        // Wing's Shadow.
        new(4723, Dragonfall, 10, [1718, 1735, 1730, 1733, 1734],
        [
            new(-17166, -15021,
                "Assist the Olmakhan in disrupting local Brandstorms.",
                "Protect the engineers while they install ley reflectors in the Underworld.",
                Mender,
                "Escort Soul Binders to the Crystal Bloom camp."),
            new(-6235, -26915, Ley),
            new(-30325, -26038, Ley),
            new(-33430, -3726, Ley),
            new(-8982, -15131, Cull),
            new(-16448, -25970, Cull),
            new(-33250, -6705, Cull),
            new(-35322, -15942, "Defeat the Arbiter of the Dead."),
            new(-21364, -20455, Storm),
            new(-23574, -6795, Patrol),
            new(-28115, -29180, Pilot),
            new(-21613, -17754, Skritt),
            new(-20358, -8180, Skritt)
        ]),

        // Cutting Weeds, in Melandru's Lost Domain: Mist Warden Camp, Mosswood, Melandru's Chalice.
        new(4715, Dragonfall, 10, [1715, 1729, 1731],
        [
            new(23770, -22340,
                "Assist the Mist Wardens in disrupting local Brandstorms.",
                "Protect the engineers while they install ley reflectors in Melandru's Lost Domain.",
                Mender,
                "Escort Melandru's Tears to the Olmakhan camp."),
            new(29472, -21117, Cull),
            new(16228, -25886, Storm),
            new(10946, -9415, "Defend your allies as they construct a Brandstorm disruptor."),
            new(32309, -11914, Pilot),
            new(14465, -7591, Skritt),
            new(39572, -14164, Skritt)
        ])
    ];

    /// <summary>The part of a map an achievement's events are in, or null for every other one.</summary>
    public static EventRegion? For(int achievement) =>
        All.FirstOrDefault(region => region.Achievement == achievement);
}

/// <summary>A named area's border, in continent coordinates.</summary>
public sealed record AreaOutline(string Name, IReadOnlyList<(double X, double Y)> Points);
