using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Services;
using Xunit;

namespace GuildWarsCompanion.Tests;

public class GuideDailiesTests
{
    private static readonly DateTimeOffset Reset = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);

    private static Dictionary<int, AccountAchievement> Progress(params AccountAchievement[] entries) =>
        entries.ToDictionary(entry => entry.Id);

    private static AccountAchievement Care(int current, bool done = false, bool? unlocked = true) =>
        new(GuideDailies.SkyscaleCare, current, 13, done, 0, Unlocked: unlocked);

    [Fact]
    public void Todays_baseline_is_the_last_reading_before_the_reset()
    {
        var baseline = GuideDailies.Baseline(7, null, (5, Reset.AddHours(-3)), Reset);

        Assert.Equal((5, true), baseline);
    }

    [Fact]
    public void A_baseline_kept_today_holds_however_often_the_page_is_read()
    {
        var baseline = GuideDailies.Baseline(9, [GuideDailies.Day(Reset), 5, 1], (8, Reset.AddHours(2)), Reset);

        Assert.Equal((5, true), baseline);
    }

    [Fact]
    public void Without_a_reading_from_before_the_reset_today_counts_from_now()
    {
        Assert.Equal((7, false), GuideDailies.Baseline(7, null, (6, Reset.AddHours(1)), Reset));
        Assert.Equal((7, false), GuideDailies.Baseline(7, [GuideDailies.Day(Reset) - 1, 3, 1], null, Reset));
    }

    [Fact]
    public void The_hatchling_row_counts_todays_feeds_up_to_four()
    {
        var row = Assert.Single(GuideDailies.Rows(Progress(Care(8)), (5, true)));

        Assert.Equal(3, row.Done);
        Assert.Equal(4, row.Total);
        Assert.Equal("Skyscale Care: 8 of 13", row.Caption);
        Assert.Equal("unlock-guide?key=skyscale", row.Route);

        Assert.Equal(4, GuideDailies.Rows(Progress(Care(12)), (5, true))[0].Done);
    }

    [Fact]
    public void A_count_from_the_first_look_today_says_so()
    {
        var row = GuideDailies.Rows(Progress(Care(8)), (8, false))[0];

        Assert.Equal(0, row.Done);
        Assert.Contains("counted from your first look today", row.Caption);
    }

    [Fact]
    public void Nothing_shows_for_a_collection_locked_finished_or_never_started()
    {
        Assert.Empty(GuideDailies.Rows(Progress(Care(0, unlocked: false)), null));
        Assert.Empty(GuideDailies.Rows(Progress(Care(13, done: true)), null));
        Assert.Empty(GuideDailies.Rows(Progress(), null));
    }

    [Fact]
    public void The_druid_fragments_show_while_the_druid_stone_is_under_way()
    {
        var row = Assert.Single(GuideDailies.Rows(Progress(new AccountAchievement(3402, 2, 7, false, 0)), null));

        Assert.Equal("5 a day", row.Progress);
        Assert.Equal("unlock-guide?key=aurora", row.Route);

        var finished = Progress(new AccountAchievement(3402, 7, 7, true, 0), new AccountAchievement(3436, 32, 32, true, 0));
        Assert.Empty(GuideDailies.Rows(finished, null));
    }
}
