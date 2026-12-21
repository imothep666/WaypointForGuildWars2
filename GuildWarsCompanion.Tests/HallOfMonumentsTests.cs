using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Services;
using Xunit;

namespace GuildWarsCompanion.Tests;

/// <summary>
/// The hall as the live API shaped it on 2026-12-21: objectives with one tier of 2 and no reward,
/// tiered masteries counting them, and the original game's hall in points.
/// </summary>
public class HallOfMonumentsTests
{
    private static Achievement Objective(int id, string name) =>
        new(id, name, null, null, "Default", ["Permanent"], [new AchievementTier(2, 0)]);

    private static Achievement Tiered(int id, string name, params int[] tiers) =>
        new(id, name, null, null, "Default", ["Permanent"],
            [.. tiers.Select(count => new AchievementTier(count, 5))],
            Rewards: [new AchievementReward("Item", 1, 1)]);

    private static Achievement Legacy(int id, string name, int points) =>
        new(id, name, null, null, "Default", ["Permanent"], [new AchievementTier(points, 50)]);

    private static AccountAchievement Has(int id, int current, int max, bool done) => new(id, current, max, done, 0);

    private static readonly IReadOnlyList<MonumentSource> Sources =
    [
        new(497, "Player vs. Player", 2, [20, 21]),
        new(499, "Fundamentals", 1, [10, 11, 12]),
        new(500, "Monuments: Guild Wars 2", 4, [1, 2, 3, 13]),
        new(11, "Monuments: Guild Wars", 5, [111, 112, 113, 141])
    ];

    private static readonly Dictionary<int, Achievement> Details = new[]
    {
        Tiered(1, "Monument to Fundamentals Mastery", 7, 14, 21, 28, 35),
        Tiered(2, "Monument to Player vs. Player Mastery", 4, 8, 12, 16, 20),
        Tiered(3, "Hall of Monuments Mastery", 3, 4, 5, 6, 7, 8),
        Objective(13, "Monument to Fundamentals Mastery"),
        Objective(10, "Map Completion: Waypoints Unlocked"),
        Objective(11, "Fractal Expert"),
        Objective(12, "Big Spender: Fundamentals"),
        Objective(20, "God of the Mists"),
        Objective(21, "Gladiator: Tier 5"),
        Legacy(111, "Traveler", 5),
        Legacy(112, "Guild Warrior", 10),
        Legacy(113, "Rift Warden", 15),
        Legacy(141, "God Walking Amongst Mortals", 1)
    }.ToDictionary(achievement => achievement.Id);

    private static readonly Dictionary<int, AccountAchievement> Account = new[]
    {
        Has(1, 9, 35, false),
        Has(10, 2, 2, true),
        Has(111, 5, 5, true),
        Has(112, 10, 10, true),
        Has(113, 13, 15, false)
    }.ToDictionary(achievement => achievement.Id);

    [Fact]
    public void A_mastery_says_how_far_it_is_and_where_the_next_tier_is()
    {
        var view = HallOfMonuments.Read(Sources, Details, Account);

        var fundamentals = Assert.Single(view.Tracks, track => track.Id == 1);
        Assert.Equal(9, fundamentals.Current);
        Assert.Equal(35, fundamentals.Max);
        Assert.Equal(14, fundamentals.Next);
        Assert.False(fundamentals.Done);
        Assert.Equal("9 of 35 · next at 14", fundamentals.Line);
    }

    [Fact]
    public void A_track_the_account_has_not_started_reads_as_nought_with_the_first_tier_next()
    {
        var pvp = Assert.Single(HallOfMonuments.Read(Sources, Details, Account).Tracks, track => track.Id == 2);

        Assert.Equal(0, pvp.Current);
        Assert.Equal(4, pvp.Next);
    }

    [Fact]
    public void The_claim_shaped_entries_among_the_tracks_are_left_out_and_the_furthest_comes_first()
    {
        var tracks = HallOfMonuments.Read(Sources, Details, Account).Tracks;

        Assert.DoesNotContain(tracks, track => track.Id == 13);
        Assert.Equal(1, tracks[0].Id);
    }

    [Fact]
    public void Categories_come_in_panel_order_with_counts_and_only_the_open_objectives()
    {
        var categories = HallOfMonuments.Read(Sources, Details, Account).Categories;

        Assert.Equal(["Fundamentals", "Player vs. Player"], categories.Select(category => category.Name));
        Assert.Equal("1 of 3 done", categories[0].Summary);
        Assert.Equal(["Big Spender: Fundamentals", "Fractal Expert"], categories[0].Open.Select(open => open.Name));
        Assert.Equal("achievement?id=11", categories[0].Open[1].Route);
    }

    [Fact]
    public void The_original_hall_counts_points_and_names_the_next_title()
    {
        var legacy = HallOfMonuments.Read(Sources, Details, Account).Legacy;

        Assert.NotNull(legacy);
        Assert.Equal(13, legacy.Points);
        Assert.Equal("Rift Warden", legacy.NextTitle);
        Assert.Equal("13 points · next title, Rift Warden, at 15", legacy.Line);
    }

    [Fact]
    public void A_title_earned_in_Guild_Wars_itself_is_not_a_step_on_the_points_ladder()
    {
        var legacy = HallOfMonuments.Read(Sources, Details, Account).Legacy!;

        Assert.NotEqual("God Walking Amongst Mortals", legacy.NextTitle);
        Assert.Equal(15, legacy.NextAt);
    }

    [Fact]
    public void Without_progress_everything_is_open_and_nothing_breaks()
    {
        var view = HallOfMonuments.Read(Sources, Details, null);

        Assert.All(view.Tracks, track => Assert.Equal(0, track.Current));
        Assert.Equal(3, view.Categories[0].Open.Count);
        Assert.Equal(0, view.Legacy!.Points);
        Assert.Equal("Traveler", view.Legacy.NextTitle);
    }

    [Fact]
    public void A_finished_track_says_so()
    {
        var account = new Dictionary<int, AccountAchievement>(Account) { [2] = Has(2, 20, 20, true) };

        var pvp = Assert.Single(HallOfMonuments.Read(Sources, Details, account).Tracks, track => track.Id == 2);

        Assert.True(pvp.Done);
        Assert.Null(pvp.Next);
        Assert.Equal("All 20", pvp.Line);
    }
}
