using System.Globalization;

using GuildWarsCompanion.Bridge.Protocol;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Localization;
using GuildWarsCompanion.Services;

using Xunit;

namespace GuildWarsCompanion.Tests;

/// <summary>
/// An achievement that counts events in one part of a map: its marks, its count, and the waypoint
/// it sends somebody to.
/// </summary>
public sealed class EventRegionTests : IDisposable
{
    private const int Underworld = 4723;

    /// <summary>Dragonfall, as /v2/maps gives it.</summary>
    private static readonly MapInfo Map = new(
        1317, "Dragonfall", 12, 1, 1, [[43968, 48384], [47424, 51200]], Type: "Public",
        MapRect: [[-39936, -33792], [43008, 33792]]);

    private static readonly CompassTarget Forest =
        new("Burning Forest Waypoint", TargetKind.Waypoint, 1317, "Dragonfall", 44341.9, 48961.8);

    private static readonly CompassTarget Olmakhan =
        new("The Underworld Waypoint", TargetKind.Waypoint, 1317, "Dragonfall", 44863.7, 50382);

    private static readonly CompassTarget Domain =
        new("Melandru's Lost Domain Waypoint", TargetKind.Waypoint, 1317, "Dragonfall", 46579, 50768.9);

    /// <summary>Nearer the camp than its waypoint, and no waypoint.</summary>
    private static readonly CompassTarget Outpost =
        new("Olmakhan Outpost", TargetKind.Landmark, 1317, "Dragonfall", 44896.5, 50446.8);

    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "gw2-events-tests-" + Guid.NewGuid().ToString("N"));

    private readonly Objective _objective = new();
    private readonly CollectionHunt _hunt;

    public EventRegionTests()
    {
        Directory.CreateDirectory(_folder);

        _hunt = new CollectionHunt(
            new MarkerStore(new AppEnvironment(_folder, _folder, "1.0")), _objective,
            (_, _) => Task.FromResult<AccountAchievement?>(null));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private static EventRegion Region => EventRegions.For(Underworld)!;

    private void Start(int counted = 2) => _hunt.Start(Region, "Life in the Underworld", counted, Olmakhan);

    private static AccountAchievement Account(int current, bool done = false) =>
        new(Underworld, current, 10, done, 0);

    [Fact]
    public void Each_part_sends_to_its_own_camp()
    {
        CompassTarget[] marks = [Outpost, Domain, Forest, Olmakhan];

        Assert.Same(Forest, EventRegions.For(4740)!.Camp(Map, marks));
        Assert.Same(Olmakhan, EventRegions.For(4723)!.Camp(Map, marks));
        Assert.Same(Domain, EventRegions.For(4715)!.Camp(Map, marks));
        Assert.Null(Region.Camp(Map, [Outpost]));
        Assert.Null(EventRegions.For(4707));
    }

    [Fact]
    public void Every_place_is_on_its_map_and_no_area_is_in_two_parts()
    {
        Assert.All(EventRegions.All.SelectMany(region => region.Places),
            place => Assert.True(MapSpace.Inside(place.MapX, place.MapY, Map.MapArea!.Value)));

        var sectors = EventRegions.All.SelectMany(region => region.Sectors).ToList();
        Assert.Equal(sectors.Count, sectors.Distinct().Count());
    }

    [Fact]
    public void The_places_are_marked_on_their_map_alone_and_stay_the_same_objects()
    {
        Start();

        var marks = _hunt.OnMap(Map);

        Assert.Equal(Region.Places.Count, marks.Count);
        Assert.All(marks, mark => Assert.Equal(TargetKind.Event, mark.Kind));
        Assert.Same(marks[0], _hunt.OnMap(Map)[0]);
        Assert.Empty(_hunt.OnMap(Map with { Id = 15 }));

        // The camp has several, and says which; a place with one is called after it.
        Assert.Equal("4 events take place here", marks[0].Name);
        Assert.Equal(4, marks[0].Hint!.Split('\n').Length);
        Assert.Contains(marks, mark => mark is { Name: "Defeat the Arbiter of the Dead.", Hint: null });
    }

    /// <summary>Nothing says which event is running, so arriving asks for no next one.</summary>
    [Fact]
    public void The_camp_is_the_objective_and_nothing_follows_it()
    {
        Start();
        Assert.Same(Olmakhan, _objective.Chosen);

        Assert.False(_hunt.Reached());
        _objective.Choose(null);
        _hunt.Follow(new GameState(1, "Somebody", 4, 0, 0, false, 1317, 0, 5, 0, UiState.None, 44900, 50400), Map);

        Assert.Null(_objective.Chosen);
    }

    [Fact]
    public void The_count_goes_down_as_the_account_has_them_and_never_back_up()
    {
        Start();
        Assert.Equal(8, _hunt.EventsLeft);

        var version = _hunt.Version;
        _hunt.Learn(Account(5));
        Assert.Equal((5, version + 1), (_hunt.EventsLeft, _hunt.Version));

        _hunt.Learn(Account(3));
        Assert.Equal((5, version + 1), (_hunt.EventsLeft, _hunt.Version));
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(0, true)]
    public void It_goes_once_they_are_all_done(int current, bool done)
    {
        Start();

        _hunt.Learn(Account(current, done));

        Assert.Null(_hunt.Achievement);
        Assert.Null(_hunt.Region);
        Assert.Null(_objective.Chosen);
        Assert.Empty(_hunt.OnMap(Map));
    }

    [Fact]
    public void Hiding_it_leaves_an_objective_chosen_since()
    {
        Start();
        _objective.Choose(Domain);

        _hunt.Stop();

        Assert.Same(Domain, _objective.Chosen);
    }

    [Fact]
    public void Every_event_has_its_German_name()
    {
        var was = CultureInfo.CurrentUICulture;

        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");

            Assert.All(EventRegions.All.SelectMany(region => region.Places).SelectMany(place => place.Events),
                name => Assert.NotEqual(name, L.TIn("event", name)));
        }
        finally
        {
            CultureInfo.CurrentUICulture = was;
        }
    }
}
