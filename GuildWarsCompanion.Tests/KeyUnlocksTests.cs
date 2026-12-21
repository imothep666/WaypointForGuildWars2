using System.Text.Json;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Services;
using Xunit;

namespace GuildWarsCompanion.Tests;

public class KeyUnlocksTests
{
    [Fact]
    public void Mounts_come_in_the_order_the_game_hands_them_out_and_say_which_are_in()
    {
        var mounts = KeyUnlocks.Read(["raptor", "SKIMMER", "jackal"], [])[0];

        Assert.Equal(9, mounts.Rows.Count);
        Assert.Equal("Raptor", mounts.Rows[0].Name);
        Assert.Equal("Siege Turtle", mounts.Rows[^1].Name);
        Assert.Equal([true, false, true, true, false, false, false, false, false],
            mounts.Rows.Select(row => row.Unlocked == true));
        Assert.Equal("3 of 9 unlocked", mounts.Summary);
    }

    [Fact]
    public void A_mount_with_a_guide_opens_it_and_the_rest_say_how_to_get_them()
    {
        var rows = KeyUnlocks.Read([], [])[0].Rows;

        Assert.Equal(["griffon", "skyscale", "turtle"], rows.Where(row => row.HasGuide).Select(row => row.GuideKey));
        Assert.All(rows.Where(row => !row.HasGuide), row => Assert.True(row.HasHint));
        Assert.Equal("the way there", rows.Single(row => row.GuideKey == "griffon").Status);
    }

    [Fact]
    public void An_unlocked_mount_keeps_its_guide_but_drops_its_hint()
    {
        var rows = KeyUnlocks.Read(["griffon", "raptor"], [])[0].Rows;

        var griffon = rows.Single(row => row.GuideKey == "griffon");
        Assert.True(griffon.HasGuide);
        Assert.Equal("unlocked", griffon.Status);
        Assert.False(rows[0].HasHint);
    }

    [Fact]
    public void A_legendary_counts_once_the_armory_lists_it()
    {
        var legendaries = KeyUnlocks.Read([], [81908])[2];

        Assert.Equal(["vision", "aurora"], legendaries.Rows.Select(row => row.GuideKey));
        Assert.Equal([false, true], legendaries.Rows.Select(row => row.Unlocked == true));
        Assert.Equal("1 of 2 unlocked", legendaries.Summary);
    }

    [Fact]
    public void A_key_that_cannot_read_says_so_rather_than_nothing_unlocked()
    {
        var groups = KeyUnlocks.Read(null, null);

        Assert.All(groups, group => Assert.All(group.Rows, row => Assert.Null(row.Unlocked)));
        Assert.Contains("'unlocks'", groups[0].Summary);
        Assert.Contains("'progression'", groups[1].Summary);
        Assert.Contains("armory", groups[2].Summary);
        Assert.Equal("", groups[0].Rows[0].Status);
    }

    private static IReadOnlyList<KeyUnlock> Features(
        IReadOnlyCollection<AccountMastery>? masteries, IReadOnlyCollection<int>? skiffs = null,
        IReadOnlyDictionary<int, AccountAchievement>? achievements = null) =>
        KeyUnlocks.Read([], [], masteries, skiffs, achievements)[1].Rows;

    [Fact]
    public void Gliding_needs_its_first_level_trained_not_just_the_track()
    {
        Assert.False(Features([new AccountMastery(KeyUnlocks.GlidingTrack)], [])[0].Unlocked);
        Assert.True(Features([new AccountMastery(KeyUnlocks.GlidingTrack, 0)], [])[0].Unlocked);
    }

    [Fact]
    public void The_skiff_is_there_once_its_fishing_skiff_skin_is()
    {
        Assert.False(Features([], [428])[1].Unlocked);
        Assert.True(Features([], [428, KeyUnlocks.FishingSkiff])[1].Unlocked);
    }

    [Fact]
    public void The_jade_bot_comes_with_its_track_or_its_chapter()
    {
        Assert.True(Features([new AccountMastery(KeyUnlocks.JadeBotTrack)])[2].Unlocked);
        Assert.True(Features([], achievements: new Dictionary<int, AccountAchievement>
        {
            [KeyUnlocks.ScenicRoute] = new(KeyUnlocks.ScenicRoute, 0, 0, true, 0)
        })[2].Unlocked);
        Assert.False(Features([], achievements: new Dictionary<int, AccountAchievement>())[2].Unlocked);
        Assert.Null(Features(null)[2].Unlocked);
    }

    [Fact]
    public void A_mastery_track_without_a_level_is_unlocked_but_untrained()
    {
        var tracks = JsonSerializer.Deserialize("[{\"id\":8},{\"id\":33,\"level\":0}]",
            Gw2JsonContext.Default.ListAccountMastery)!;

        Assert.Null(tracks[0].Level);
        Assert.Equal(new Dictionary<int, int> { [33] = 0 }, AccountMastery.Trained(tracks));
    }
}
