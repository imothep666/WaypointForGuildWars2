using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Services;

using Xunit;

namespace GuildWarsCompanion.Tests;

/// <summary>
/// An unlock the API does not link up, written out by hand: the account's state laid over it.
/// </summary>
public class UnlockGuideTests
{
    // A story step, then a collection of two parts, then a mastery level.
    private static readonly UnlockPath Path = new("Way", "Needs it.", "Note.",
    [
        new UnlockStage(null, [UnlockStep.Story("Finish the chapter.")]),
        new UnlockStage(10, [UnlockStep.Achievement(11), UnlockStep.Achievement(12)]),
        new UnlockStage(null, [UnlockStep.Mastery(21, 1)])
    ]);

    private static Achievement Detail(int id, string name, params string[] flags) =>
        new(id, name, null, null, "Default", flags, null);

    // Part B has to be unlocked, as the skyscale's later collections do.
    private static readonly Dictionary<int, Achievement> Names = new()
    {
        [10] = Detail(10, "Stage"), [11] = Detail(11, "Part A"), [12] = Detail(12, "Part B", "RequiresUnlock")
    };

    private static readonly Dictionary<(int, int), string> MasteryNames = new() { [(21, 1)] = "Rift Repair" };

    private static UnlockPathView Read(
        Dictionary<int, AccountAchievement>? progress, Dictionary<int, int>? masteries = null) =>
        UnlockReading.Path(Path, Names, progress, masteries ?? [], MasteryNames);

    private static IEnumerable<GoalLine> Lines(UnlockPathView view) => view.Stages.SelectMany(stage => stage.Lines);

    [Fact]
    public void Untouched_the_first_step_is_next()
    {
        var view = Read([]);

        Assert.Equal(["next", null, null, null], Lines(view).Select(line => line.Note));
        Assert.Equal("Finish the chapter.", Lines(view).First().Text);
        Assert.Equal("0 of 4 steps", view.StateText);
    }

    [Fact]
    public void A_started_part_ticks_the_story_before_it_and_opens_its_stage()
    {
        var view = Read(new() { [11] = new(11, 3, 21, false, 0), [12] = new(12, 0, 5, false, 0, Unlocked: true) });

        Assert.Equal([true, false, false, false], Lines(view).Select(line => line.Done));
        Assert.Equal([null, "next · 3 of 21", "next", null], Lines(view).Select(line => line.Note));
    }

    [Fact]
    public void A_part_still_to_be_unlocked_says_locked_not_next()
    {
        var view = Read(new() { [11] = new(11, 3, 21, false, 0) });

        Assert.Equal([null, "next · 3 of 21", "locked", null], Lines(view).Select(line => line.Note));
    }

    [Fact]
    public void An_unlocked_part_not_yet_started_still_ticks_what_comes_before_it()
    {
        var view = Read(new() { [12] = new(12, 0, 5, false, 0, Unlocked: true) });

        Assert.True(Lines(view).First().Done);
        Assert.Equal("next", Lines(view).ElementAt(2).Note);
    }

    [Fact]
    public void A_journal_step_reads_as_its_name_and_what_it_is_for()
    {
        var path = new UnlockPath("Way", "", "", [new UnlockStage(null, [UnlockStep.Achievement(11, "story, episode 4")])]);

        var line = UnlockReading.Path(path, Names, new Dictionary<int, AccountAchievement>(), new Dictionary<int, int>(), MasteryNames).Stages[0].Lines[0];

        Assert.Equal(("Part A — story, episode 4", "achievement?id=11"), (line.Text, line.Route));
    }

    [Fact]
    public void A_stage_done_moves_next_on_to_the_mastery()
    {
        var view = Read(new()
        {
            [10] = new(10, 2, 2, true, 0), [11] = new(11, 21, 21, true, 0), [12] = new(12, 5, 5, true, 0)
        });

        var mastery = Lines(view).Last();

        Assert.Equal(("Mastery: Rift Repair", "next"), (mastery.Text, mastery.Note));
        Assert.True(view.Stages[1].Heading!.Done);
    }

    [Fact]
    public void A_mastery_level_counts_from_zero()
    {
        // Level 0 of the track is its first level; this step wants the second.
        Assert.False(Lines(Read([], new() { [21] = 0 })).Last().Done);
        Assert.True(Lines(Read([], new() { [21] = 1 })).Last().Done);
    }

    [Fact]
    public void A_trained_mastery_ticks_everything_before_it_but_achievements()
    {
        var view = Read([], new() { [21] = 2 });

        // The story is inferred; the parts are the account's own word and stay as they are.
        Assert.Equal([true, false, false, true], Lines(view).Select(line => line.Done));
    }

    [Fact]
    public void All_done_reads_as_done()
    {
        var view = Read(new()
        {
            [10] = new(10, 2, 2, true, 0), [11] = new(11, 21, 21, true, 0), [12] = new(12, 5, 5, true, 0)
        }, new() { [21] = 1 });

        Assert.True(view.Done);
        Assert.Equal("Done", view.StateText);
        Assert.All(Lines(view), line => Assert.Null(line.Note));
    }

    [Fact]
    public void Without_the_progress_nothing_is_marked()
    {
        var view = UnlockReading.Path(Path, Names, null, null, MasteryNames);

        Assert.All(Lines(view), line => Assert.Null(line.Note));
        Assert.Contains("progression", view.StateText);
    }

    [Fact]
    public void Each_achievement_opens_its_guide_and_story_opens_nothing()
    {
        var lines = Lines(Read([])).ToList();

        Assert.Null(lines[0].Route);
        Assert.Equal("achievement?id=11", lines[1].Route);
        Assert.Equal("achievement?id=10", Read([]).Stages[1].Heading!.Route);
    }

    public static TheoryData<string, int> Guides => new() { { "skyscale", 2 }, { "griffon", 1 }, { "vision", 1 }, { "aurora", 1 }, { "turtle", 1 } };

    [Theory]
    [MemberData(nameof(Guides))]
    public void Each_guide_has_its_ways_and_every_step_names_a_real_thing(string key, int ways)
    {
        var guide = UnlockGuides.ByKey(key.ToUpperInvariant())!;

        Assert.Equal((key, ways), (guide.Key, guide.Paths.Count));
        // A mount is read from the account's mounts, a legendary from its armory.
        Assert.True(guide.MountType == key ^ guide.LegendaryItem is not null);
        Assert.All(guide.Paths.SelectMany(path => path.Stages).SelectMany(stage => stage.Steps),
            step => Assert.True(step.Kind == UnlockStepKind.Story ? step.Text is { Length: > 0 } : step.Id > 0));

        // No achievement twice: a repeat would tick twice and say "next" twice.
        var ids = guide.Paths.SelectMany(path => path.Stages)
            .SelectMany(stage => stage.Steps.Where(step => step.Kind == UnlockStepKind.Achievement).Select(step => step.Id)
                .Concat(stage.Heading is { } heading ? [heading] : []))
            .ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void The_mount_state_says_what_is_known() =>
        Assert.Equal(
            ["Unlocked on this account.", "Not unlocked yet. Either way below is enough.", "Not unlocked yet."],
            [UnlockReading.State(true, 2), UnlockReading.State(false, 2), UnlockReading.State(false, 1)]);

    [Fact]
    public void An_unknown_guide_is_none() => Assert.Null(UnlockGuides.ByKey("raptor"));
}
