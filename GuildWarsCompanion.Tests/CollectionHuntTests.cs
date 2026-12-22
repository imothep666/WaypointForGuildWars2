using System.IO.Compression;
using System.Text;

using GuildWarsCompanion.Bridge.Protocol;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

using Xunit;

namespace GuildWarsCompanion.Tests;

/// <summary>
/// A collection's missing entries: read out of a pack, put on the map, and walked one by one.
/// </summary>
public sealed class CollectionHuntTests : IDisposable
{
    private const int Scales = 4707;

    /// <summary>Queensdale, with both its rectangles, so a pack's metres can be placed.</summary>
    private static readonly MapInfo Map = new(
        15, "Queensdale", 4, 1, 1, [[42624, 28032], [46208, 30464]], Type: "Public",
        MapRect: [[-43008, -27648], [43008, 30720]]);

    private readonly string _folder =
        Path.Combine(Path.GetTempPath(), "gw2-hunt-tests-" + Guid.NewGuid().ToString("N"));

    private readonly Objective _objective = new();
    private readonly Clock _clock = new();
    private readonly CollectionHunt _hunt;

    private AccountAchievement? _account;
    private int _asked;

    public CollectionHuntTests()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "markers"));

        // Three scales in a row eastwards, the third twice as two packs would have it, and one
        // of another achievement.
        File.WriteAllText(Path.Combine(_folder, "markers", "packs.tsv"), MarkerIndex.Write(
            [new MarkerPackRecord("a", "https://example.org/a.taco", "A", "", "", 0, 0, 0, 7, 0)]));
        File.WriteAllText(Path.Combine(_folder, "markers", "a.places"), CollectionPlaces.Write(
        [
            Place(0, 0, "On a ledge."), Place(1, 100, "In a cave."), Place(2, 200, ""), Place(2, 200.5, "Again."),
            new StoredPlace(1, 0, 15, 50, 0, null, "Other", "")
        ]));

        _hunt = new CollectionHunt(
            new MarkerStore(new AppEnvironment(_folder, _folder, "1.0")), _objective,
            (_, _) => { _asked++; return Task.FromResult(_account); }, _clock);
    }

    private static StoredPlace Place(int bit, double x, string hint) =>
        new(Scales, bit, 15, x, 0, 12.5, "Scale", hint);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private void Start() => _hunt.Start(Scales, "Skyscale Scales",
        new Dictionary<int, string> { [0] = "Scale", [1] = "Scale", [2] = "Green Scale" }, 21);

    /// <summary>The character standing this many metres east of the first scale.</summary>
    private static GameState At(double metres, int map = 15)
    {
        var (x, z) = MapSpace.FromMetres(metres, 0);
        var at = MapSpace.ToContinent(x, z, Map.MapArea!.Value, Map.ContinentArea!.Value);

        return new GameState(1, "Somebody", 4, 0, 0, false, map, 0, 5, 0, UiState.None, (float)at.X, (float)at.Y);
    }

    // --- reading a pack ------------------------------------------------------

    private static IReadOnlyList<StoredPlace> Read(params string[] documents)
    {
        var buffer = new MemoryStream();

        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            for (var i = 0; i < documents.Length; i++)
            {
                using var writer = new StreamWriter(zip.CreateEntry($"{i}.xml").Open(), Encoding.UTF8);
                writer.Write(documents[i]);
            }

        buffer.Position = 0;

        return MarkerPack.ReadPlaces(buffer);
    }

    private const string Tree = """
        <OverlayData><MarkerCategory name="TW"><MarkerCategory name="scales" achievementId="4707">
          <MarkerCategory name="scale01" achievementBit="0" tip-name="Scale #01" tip-description="On a&#10; ledge." />
          <MarkerCategory name="scale02" achievementbit="1" />
        </MarkerCategory><MarkerCategory name="lost" achievementId="4692" /></MarkerCategory></OverlayData>
        """;

    private const string Points = """
        <OverlayData><POIs>
          <POI MapID="1317" xpos="-1.5" ypos="112.5" zpos="2" type="tw.scales.scale01" />
          <POI MapID="1317" xpos="3" ypos="4" zpos="5" type="tw.scales.scale02" achievementBit="7" />
          <POI MapID="1317" xpos="3" ypos="4" zpos="5" type="tw.lost" />
          <POI MapID="1317" xpos="3" ypos="4" zpos="5" type="tw.other" />
        </POIs></OverlayData>
        """;

    /// <summary>The points before the tree they hang on, as documents in a zip may come.</summary>
    [Fact]
    public void A_point_takes_its_achievement_from_the_categories_above_it()
    {
        var places = Read(Points, Tree);

        Assert.Equal(new StoredPlace(4707, 0, 1317, -1.5, 2, 112.5, "Scale #01", "On a ledge."), places[0]);
    }

    [Fact]
    public void What_the_point_says_itself_wins() => Assert.Equal(7, Read(Tree, Points)[1].Bit);

    /// <summary>An achievement with no entry could never be ticked off, and most points have neither.</summary>
    [Fact]
    public void A_point_without_an_entry_is_left_out() => Assert.Equal(2, Read(Tree, Points).Count);

    [Fact]
    public void A_broken_document_costs_only_itself() =>
        Assert.Equal(2, Read("<OverlayData><MarkerCategory", Tree, Points).Count);

    [Fact]
    public void Places_survive_being_written_and_read()
    {
        StoredPlace[] places = [Place(3, -1.25, "Up, then\tleft."), Place(4, 2, "") with { MetresUp = null }];

        Assert.Equal([places[0] with { Hint = "Up, then left." }, places[1]],
            CollectionPlaces.Read(CollectionPlaces.Write(places)));
        Assert.Empty(CollectionPlaces.Read("places 99\n1\t2\t3"));
    }

    // --- the marks -----------------------------------------------------------

    [Fact]
    public void Nothing_is_marked_until_a_collection_is_started() => Assert.Empty(_hunt.OnMap(Map));

    [Fact]
    public void Each_missing_entry_is_marked_once_and_told_apart()
    {
        Start();

        var marks = _hunt.OnMap(Map);

        Assert.Equal(["Scale #1", "Scale #2", "Green Scale"], marks.Select(mark => mark.Name));
        Assert.Equal(["On a ledge.", "In a cave.", null], marks.Select(mark => mark.Hint));
        Assert.All(marks, mark => Assert.Equal((TargetKind.Collectible, 12.5), (mark.Kind, mark.Up)));
        Assert.Equal(3, _hunt.LeftOn(Map));
    }

    /// <summary>The screens know the chosen mark by reference.</summary>
    [Fact]
    public void A_mark_is_the_same_object_every_time()
    {
        Start();

        Assert.Same(_hunt.OnMap(Map)[1], _hunt.OnMap(Map)[1]);
    }

    [Fact]
    public void What_the_account_has_found_leaves_the_map()
    {
        Start();
        var version = _hunt.Version;

        _hunt.Learn(new AccountAchievement(Scales, 1, 3, false, 0, [1]));

        Assert.Equal(["Scale #1", "Green Scale"], _hunt.OnMap(Map).Select(mark => mark.Name));
        Assert.NotEqual(version, _hunt.Version);
    }

    // --- one after the other -------------------------------------------------

    [Fact]
    public void The_nearest_is_the_first_objective_and_the_next_nearest_follows()
    {
        Start();
        _hunt.Follow(At(90), Map);
        Assert.Equal("Scale #2", _objective.Chosen?.Name);

        Assert.True(_hunt.Reached());
        _hunt.Follow(At(100 + 10), Map);
        Assert.Equal("Green Scale", _objective.Chosen?.Name);

        // Reached is not found: the mark waits for the account.
        Assert.Equal(3, _hunt.LeftOn(Map));
    }

    [Fact]
    public void With_everything_reached_the_objective_is_put_down()
    {
        Start();

        for (var i = 0; i < 3; i++)
        {
            _hunt.Follow(At(0), Map);
            Assert.True(_hunt.Reached());
        }

        _hunt.Follow(At(0), Map);

        Assert.Null(_objective.Chosen);
    }

    [Fact]
    public void An_objective_chosen_by_hand_is_left_alone()
    {
        Start();
        var own = new CompassTarget("Farm", TargetKind.Heart, 15, "Queensdale", 1, 1);
        _objective.Choose(own);

        _hunt.Follow(At(0), Map);

        Assert.Same(own, _objective.Chosen);
        Assert.False(_hunt.Reached());
    }

    [Fact]
    public void A_cleared_objective_stays_cleared()
    {
        Start();
        _hunt.Follow(At(0), Map);
        _objective.Choose(null);

        _hunt.Follow(At(0), Map);

        Assert.Null(_objective.Chosen);
    }

    // --- passed over in the game ----------------------------------------------

    [Fact]
    public void Skipping_brings_the_next_nearest_and_the_first_comes_round_again()
    {
        Start();
        var names = new List<string?>();

        for (var i = 0; i < 5; i++)
        {
            _hunt.Follow(At(0), Map);
            names.Add(_objective.Chosen?.Name);
            _hunt.Skip();
        }

        // Round again from the nearest, and never the one just skipped.
        Assert.Equal(["Scale #1", "Scale #2", "Green Scale", "Scale #1", "Scale #2"], names);
        Assert.Equal(3, _hunt.LeftOn(Map));
    }

    [Fact]
    public void A_reached_entry_does_not_come_round_again()
    {
        Start();
        _hunt.Follow(At(0), Map);
        _hunt.Reached();
        _hunt.Follow(At(0), Map);
        _hunt.Skip();
        _hunt.Follow(At(0), Map);
        Assert.Equal("Green Scale", _objective.Chosen?.Name);

        _hunt.Skip();
        _hunt.Follow(At(0), Map);
        Assert.Equal("Scale #2", _objective.Chosen?.Name);
    }

    [Fact]
    public void There_is_only_a_skip_while_there_is_another_to_go_to()
    {
        Start();
        var marks = _hunt.OnMap(Map);
        Assert.True(_hunt.CanSkip(marks[0], Map));

        // Two found: the last has nowhere to skip to.
        _hunt.Learn(new AccountAchievement(Scales, 2, 3, false, 0, [1, 2]));
        Assert.False(_hunt.CanSkip(marks[0], Map));

        Assert.False(_hunt.CanSkip(new CompassTarget("Farm", TargetKind.Heart, 15, "Queensdale", 1, 1), Map));
    }

    [Fact]
    public void Skipping_leaves_an_objective_chosen_by_hand_alone()
    {
        Start();
        var own = new CompassTarget("Farm", TargetKind.Heart, 15, "Queensdale", 1, 1);
        _objective.Choose(own);
        _hunt.Follow(At(0), Map);

        _hunt.Skip();
        _hunt.Follow(At(0), Map);

        Assert.Same(own, _objective.Chosen);
    }

    /// <summary>With everything reached, going back for one that was missed used to clear it on
    /// the next report.</summary>
    [Fact]
    public void A_reached_entry_can_be_chosen_again_by_hand()
    {
        Start();

        for (var i = 0; i < 3; i++)
        {
            _hunt.Follow(At(0), Map);
            _hunt.Reached();
        }

        _hunt.Follow(At(0), Map);
        Assert.Null(_objective.Chosen);

        // The last one reached, which is the hardest to tell from being over with.
        var missed = _hunt.OnMap(Map)[2];
        _objective.Choose(missed);
        _hunt.Follow(At(0), Map);
        _hunt.Follow(At(0), Map);

        Assert.Same(missed, _objective.Chosen);
    }

    [Fact]
    public void It_says_how_far_along_the_collection_is()
    {
        Start();
        var marks = _hunt.OnMap(Map);
        Assert.Equal("18 of 21 found", _hunt.Progress(marks[0]));

        // The account's list has the ones found before the hunt too.
        _hunt.Learn(new AccountAchievement(Scales, 5, 21, false, 0, [1, 5, 6, 7, 8]));
        Assert.Equal("19 of 21 found", _hunt.Progress(marks[0]));

        Assert.Null(_hunt.Progress(new CompassTarget("Farm", TargetKind.Heart, 15, "Queensdale", 1, 1)));
    }

    /// <summary>The map on screen is not always the one the character is on.</summary>
    [Fact]
    public void Nothing_is_chosen_from_another_map()
    {
        Start();

        _hunt.Follow(At(0, map: 30), Map);

        Assert.Null(_objective.Chosen);
    }

    /// <summary>Without Blish HUD nothing says "arrived"; the account does, a little later.</summary>
    [Fact]
    public void The_account_having_the_objective_brings_the_next()
    {
        Start();
        _hunt.Follow(At(0), Map);
        Assert.Equal(0, _asked);

        _account = new AccountAchievement(Scales, 1, 3, false, 0, [0]);
        _clock.Now += TimeSpan.FromMinutes(3);
        _hunt.Follow(At(0), Map);
        _hunt.Follow(At(0), Map);

        Assert.Equal(1, _asked);
        Assert.Equal("Scale #2", _objective.Chosen?.Name);
    }

    /// <summary>The API leaves the bits out once an achievement is done.</summary>
    [Fact]
    public void A_finished_collection_takes_itself_off()
    {
        Start();
        _hunt.Follow(At(0), Map);

        _hunt.Learn(new AccountAchievement(Scales, 3, 3, true, 0, []));

        Assert.Null(_hunt.Achievement);
        Assert.Null(_objective.Chosen);
        Assert.Empty(_hunt.OnMap(Map));
    }

    [Fact]
    public void A_finished_collection_has_every_entry()
    {
        Assert.Equal([0, 1, 2], Collection.Completed(new AccountAchievement(1, 3, 3, true, 0, []), 3));
        Assert.Equal([1], Collection.Completed(new AccountAchievement(1, 1, 1, true, 0, [1]), 3));
        Assert.Empty(Collection.Completed(null, 3));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
