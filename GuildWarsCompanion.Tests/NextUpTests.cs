using GuildWarsCompanion.Data;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Services;
using Xunit;

namespace GuildWarsCompanion.Tests;

/// <summary>What Today puts first, out of everything it lists.</summary>
public class NextUpTests
{
    // Shadow Behemoth is due at 01:45, The Shatterer and Triple Trouble Wurm at 01:00.
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 1, 35, 0, TimeSpan.Zero);

    private static readonly NextFacts Nothing = new([], [], [], null, [], null);

    // An event at 01:50 for twenty minutes, and one at 02:00.
    private static readonly MetaMap Basin = new("basin", "Heart of Thorns", "Auric Basin",
        [new(0, 110, ""), new(110, 10, "Pillars"), new(120, 20, "Octovine"), new(140, 1300, "")]);

    private static VaultObjective Objective(string title, int current, int complete, bool claimed = false) =>
        new(title.GetHashCode(), title, "PvE", 10, current, complete, claimed);

    private static IReadOnlyList<TodayRow> Rows(
        NextFacts facts, DateTimeOffset? now = null, params string[] chosen) =>
        NextUp.Rows(facts, (map, name) => chosen.Contains($"{map}|{name}"), now ?? Now);

    private static IEnumerable<string> Names(IEnumerable<TodayRow> rows) => rows.Select(row => row.Name);

    [Fact]
    public void Nothing_read_is_no_rows() => Assert.Empty(Rows(Nothing));

    [Fact]
    public void Everything_comes_in_the_order_it_will_wait()
    {
        var rows = Rows(new NextFacts(
            [Objective("Daily", 0, 3)], [Objective("Weekly", 9, 10)], ["Reward"], [], [Basin],
            new TodayRow("Skyscale Scales", 7, 21, null)), null, "basin|Octovine");

        Assert.Equal(
            ["Claim your vault rewards", "Shadow Behemoth", "Octovine", "Daily", "Weekly", "Skyscale Scales"],
            Names(rows));
    }

    [Fact]
    public void Dailies_nearest_to_done_come_first_and_finished_ones_not_at_all()
    {
        var rows = Rows(Nothing with
        {
            Daily = [Objective("None", 0, 4), Objective("Half", 2, 4), Objective("Most", 3, 4),
                Objective("Taken", 4, 4, claimed: true), Objective("Waiting", 4, 4)]
        });

        Assert.Equal(["Most", "Half"], Names(rows));
        Assert.Equal("3 / 4", rows[0].Progress);
    }

    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(2, 5, false)]
    [InlineData(2, 3, true)]
    [InlineData(15, 20, true)]
    [InlineData(14, 20, false)]
    public void A_weekly_is_listed_only_when_nearly_done(int current, int complete, bool listed) =>
        Assert.Equal(listed, Rows(Nothing with { Weekly = [Objective("Weekly", current, complete)] }).Count == 1);

    [Fact]
    public void A_boss_done_today_is_not_announced()
    {
        Assert.Equal(["Shadow Behemoth"], Names(Rows(Nothing with { BossesDone = [] })).Take(1));
        Assert.DoesNotContain("Shadow Behemoth", Names(Rows(Nothing with { BossesDone = ["shadow_behemoth"] })));
    }

    [Fact]
    public void Without_todays_kills_no_boss_is_announced() =>
        Assert.Empty(Rows(Nothing with { BossesDone = null }));

    [Fact]
    public void An_event_counts_down_says_now_and_then_goes()
    {
        var facts = Nothing with { Metas = [Basin] };
        var start = new DateTimeOffset(2026, 12, 22, 2, 0, 0, TimeSpan.Zero);

        IReadOnlyList<TodayRow> At(int minutes) => Rows(facts, start.AddMinutes(minutes), "basin|Octovine");

        Assert.Empty(At(-31));
        Assert.Equal("in 30 min", At(-30).Single().Progress);
        Assert.Equal("in 1 min", At(-1).Single().Progress);
        Assert.Equal("now", At(0).Single().Progress);
        Assert.Equal("now", At(4).Single().Progress);
        Assert.Empty(At(6));
        Assert.False(At(-5).Single().HasBar);
    }

    [Fact]
    public void A_meta_nobody_asked_for_stays_off() => Assert.Empty(Rows(Nothing with { Metas = [Basin] }));

    [Fact]
    public void Chosen_metas_keep_their_place_before_a_boss_and_the_rows_stay_in_time_order()
    {
        var rows = Rows(Nothing with { Metas = [Basin], BossesDone = [] }, null, "basin|Octovine", "basin|Pillars");

        Assert.Equal(["Pillars", "Octovine"], Names(rows));
    }

    [Fact]
    public void Events_over_midnight_are_seen()
    {
        var late = new MetaMap("late", "", "Map", [new(0, 10, "First"), new(10, 1430, "")]);
        var rows = Rows(Nothing with { Metas = [late] }, new(2026, 12, 21, 23, 50, 0, TimeSpan.Zero), "late|First");

        Assert.Equal("in 10 min", rows.Single().Progress);
    }

    [Fact]
    public void Rewards_are_the_finished_objectives_and_the_tracks_own()
    {
        var track = new VaultTrack(4, 4, 20, false, [Objective("Done", 1, 1), Objective("Open", 0, 1)]);

        Assert.Equal(["Done", "Meta"], NextUp.RewardsOf(track, "Meta"));

        var row = Rows(Nothing with { Rewards = ["Done", "Meta"] }).Single();
        Assert.Equal("2", row.Progress);
        Assert.Equal("Done · Meta", row.Caption);
        Assert.False(row.IsQuiet);
    }

    // --- the guide step -------------------------------------------------------

    private static readonly UnlockGuide Guide = new("g", "Guide", null, "Guide",
    [
        new UnlockPath("Way", "", "",
        [
            new UnlockStage(10, [UnlockStep.Achievement(11), UnlockStep.Achievement(12),
                UnlockStep.Helping(13, 12, "helps"), UnlockStep.Story("Talk."), UnlockStep.Achievement(14)])
        ])
    ]);

    private static IEnumerable<int> Begun(params AccountAchievement[] progress) =>
        UnlockReading.Begun(Guide, progress.ToDictionary(entry => entry.Id)).Select(entry => entry.Id);

    [Fact]
    public void Begun_steps_come_furthest_along_first() =>
        Assert.Equal([12, 11], Begun(new(11, 7, 21, false, 0), new(12, 4, 5, false, 0), new(14, 0, 5, false, 0)));

    [Fact]
    public void Done_locked_and_foreign_achievements_are_no_step() =>
        Assert.Empty(Begun(
            new(11, 21, 21, true, 0), new(14, 1, 5, false, 0, Unlocked: false), new(99, 4, 5, false, 0)));

    [Fact]
    public void Help_is_no_longer_a_step_once_what_it_is_for_is_done()
    {
        Assert.Equal([13], Begun(new AccountAchievement(13, 6, 10, false, 0)));
        Assert.Empty(Begun(new(13, 6, 10, false, 0), new(12, 5, 5, true, 0)));
    }

    [Fact]
    public void Every_guide_is_found_by_its_own_key() =>
        Assert.All(UnlockGuides.All, guide => Assert.Equal(guide.Name, UnlockGuides.ByKey(guide.Key)?.Name));

    // --- what is read ---------------------------------------------------------

    [Fact]
    public async Task A_vault_track_from_before_the_reset_is_not_todays()
    {
        var path = Path.Combine(Path.GetTempPath(), $"next-{Guid.NewGuid():N}.db3");

        try
        {
            var store = new SnapshotStore(path);
            var track = new VaultTrack(0, 4, 20, false, [Objective("Open", 0, 1)]);
            await store.RecordAsync("vault/daily", track, Gw2JsonContext.Default.VaultTrack);

            var kept = await store.LoadAsync("vault/daily", Gw2JsonContext.Default.VaultTrack);

            Assert.True(NextUpService.IsCurrent("daily", kept!.Value.FetchedAt, DateTimeOffset.UtcNow));
            Assert.False(NextUpService.IsCurrent("daily", kept.Value.FetchedAt, DateTimeOffset.UtcNow.AddDays(1)));
            Assert.Equal("Open", kept.Value.Value.Objectives.Single().Title);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(path);
        }
    }
}
