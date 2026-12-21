using GuildWarsCompanion.Data;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Services;

using Microsoft.Data.Sqlite;

using Xunit;

namespace GuildWarsCompanion.Tests;

/// <summary>
/// Any achievement as a goal: found by name, opened with where it stands, read from the wiki, and
/// pinned to Today.
/// </summary>
public sealed class AchievementGuideTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"gw2-achievements-{Guid.NewGuid():N}.db3");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    private static AchievementEntry Entry(int id, string name, string? english = null, string category = "Slayer") =>
        new(id, name, english ?? name, category, null);

    // --- search -----------------------------------------------------------

    [Fact]
    public void An_English_name_finds_the_German_achievement()
    {
        var all = new[] { Entry(1, "Maguuma-Erkunder", "Maguuma Explorer"), Entry(2, "Zerstörer", "Slayer") };

        var found = Assert.Single(AchievementSearch.Search(all, "explorer"));

        Assert.Equal("Maguuma-Erkunder", found.Name);
    }

    [Fact]
    public void A_name_that_starts_with_the_term_comes_first()
    {
        var all = new[] { Entry(1, "Maguuma Explorer"), Entry(2, "Explorer") };

        Assert.Equal([2, 1], AchievementSearch.Search(all, "explorer").Select(entry => entry.Id));
    }

    [Fact]
    public void Nothing_typed_finds_nothing() =>
        Assert.Empty(AchievementSearch.Search([Entry(1, "Explorer")], "  "));

    // --- the catalogue ----------------------------------------------------

    private static Achievement Achievement(int id, string name, params string[] flags) =>
        new(id, name, null, null, "Default", flags, [new AchievementTier(1, 5)]);

    [Fact]
    public void The_catalogue_keeps_only_what_can_still_be_aimed_at()
    {
        var groups = new[]
        {
            new AchievementGroup("56A82BB9-6B07-4AB0-89EE-E4A6D68F5C47", "General", 6, [1]),
            new AchievementGroup("18DB115A-8637-4290-A636-821362A3C4A8", "Daily", 1, [2]),
            new AchievementGroup("A9F7378E-9C8A-48CC-9505-3094E661D5F6", "Historical", 99, [3])
        };
        var categories = new[]
        {
            new AchievementCategory(1, "Slayer", 10, "slayer.png", [new(10), new(11), new(12)]),
            new AchievementCategory(2, "Daily", 1, null, [new(20)]),
            new AchievementCategory(3, "Gone", 1, null, [new(30)])
        };
        var achievements = new Dictionary<int, Achievement>
        {
            [10] = Achievement(10, "Centaur Slayer"),
            [11] = Achievement(11, "Weekly Thing", "Weekly"),
            [20] = Achievement(20, "Daily Vista"),
            [30] = Achievement(30, "Old Event"),
            // Served by the API, listed under no heading: not in the game any more.
            [40] = Achievement(40, "Orphan")
        };

        var entry = Assert.Single(AchievementSearch.Build(groups, categories, achievements, null));

        Assert.Equal(10, entry.Id);
        Assert.Equal("Slayer", entry.Category);
        // Most achievements have no icon of their own; the heading's stands in.
        Assert.Equal("slayer.png", entry.Icon);
    }

    [Fact]
    public void The_catalogue_follows_the_panel_order()
    {
        var groups = new[]
        {
            new AchievementGroup("B", "Second", 2, [2]),
            new AchievementGroup("A", "First", 1, [1])
        };
        var categories = new[]
        {
            new AchievementCategory(1, "One", 1, null, [new(1)]),
            new AchievementCategory(2, "Two", 1, null, [new(2)])
        };
        var achievements = new Dictionary<int, Achievement> { [1] = Achievement(1, "a"), [2] = Achievement(2, "b") };

        Assert.Equal([1, 2], AchievementSearch.Build(groups, categories, achievements, null).Select(entry => entry.Id));
    }

    [Fact]
    public void An_achievement_under_two_headings_is_in_both_but_found_once()
    {
        var groups = new[] { new AchievementGroup("A", "General", 1, [1, 2]) };
        var categories = new[]
        {
            new AchievementCategory(1, "Slayer", 1, null, [new(10), new(10)]),
            new AchievementCategory(2, "Hunter", 2, null, [new(10)])
        };
        var achievements = new Dictionary<int, Achievement> { [10] = Achievement(10, "Centaur Slayer") };

        var all = AchievementSearch.Build(groups, categories, achievements, null);

        // Each heading lists it once, as the game does; the search offers it once.
        Assert.Equal([1, 2], all.Select(entry => entry.CategoryId));
        Assert.Single(AchievementSearch.Search(all, "centaur"));
    }

    [Fact]
    public void The_panel_is_groups_of_categories_in_order()
    {
        var groups = new[]
        {
            new AchievementGroup("B", "Heart of Thorns", 2, [3]),
            new AchievementGroup("A", "General", 1, [2, 1]),
            new AchievementGroup("18DB115A-8637-4290-A636-821362A3C4A8", "Daily", 0, [4])
        };
        var categories = new[]
        {
            new AchievementCategory(1, "Slayer", 2, "slayer.png", [new(10), new(11)]),
            new AchievementCategory(2, "Exploration", 1, "map.png", [new(12)]),
            new AchievementCategory(3, "Verdant Brink", 1, null, [new(13)]),
            new AchievementCategory(4, "Daily", 1, null, [new(14)])
        };
        var achievements = new[] { 10, 11, 12, 13, 14 }.ToDictionary(id => id, id => Achievement(id, $"a{id}"));

        var panel = AchievementSearch.Panel(AchievementSearch.Build(groups, categories, achievements, null));

        Assert.Equal(["General", "Heart of Thorns"], panel.Select(group => group.Name));
        Assert.Equal(["Exploration", "Slayer"], panel[0].Categories.Select(category => category.Name));
        Assert.Equal("slayer.png", panel[0].Categories[1].Icon);
        Assert.Equal([10, 11], panel[0].Categories[1].Entries.Select(entry => entry.Id));
    }

    [Fact]
    public async Task The_catalogue_is_kept_until_the_build_moves()
    {
        var cache = new Gw2Cache(_path, "de");
        await cache.InvalidateIfStaleAsync(100);

        await cache.SaveAchievementCatalogueAsync(
        [
            Entry(2, "Zwei") with { CategoryId = 7, Group = "Allgemein", CategoryIcon = "c.png" },
            Entry(1, "Eins", "One"),
            // The same one under a second heading.
            Entry(2, "Zwei") with { CategoryId = 8 }
        ]);

        Assert.True(await cache.HasAchievementCatalogueAsync());
        var stored = await cache.GetAchievementCatalogueAsync();
        Assert.Equal([2, 1, 2], stored.Select(entry => entry.Id));
        Assert.Equal("One", stored[1].EnglishName);
        Assert.Equal((7, "Allgemein", "c.png"), (stored[0].CategoryId, stored[0].Group, stored[0].CategoryIcon));
        Assert.Equal(8, stored[2].CategoryId);

        await cache.InvalidateIfStaleAsync(101);

        Assert.False(await cache.HasAchievementCatalogueAsync());
        Assert.Empty(await cache.GetAchievementCatalogueAsync());
    }

    // --- what gives what --------------------------------------------------

    [Fact]
    public async Task The_catalogue_keeps_what_each_achievement_gives()
    {
        var cache = new Gw2Cache(_path, "en");
        await cache.InvalidateIfStaleAsync(100);

        await cache.SaveAchievementCatalogueAsync(
            [Entry(1, "Exotic Hunter") with { RewardItems = [67270, 5] }, Entry(2, "Slayer")]);

        var stored = await cache.GetAchievementCatalogueAsync();

        Assert.Equal([67270, 5], stored[0].RewardItems!);
        Assert.Null(stored[1].RewardItems);
    }

    [Fact]
    public async Task A_catalogue_kept_before_rewards_is_read_again()
    {
        // A store as the last build left it: the panel without the rewards column, marked whole.
        await using (var connection = new SqliteConnection($"Data Source={_path}"))
        {
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText =
                "CREATE TABLE meta (key TEXT PRIMARY KEY, value TEXT NOT NULL);" +
                "CREATE TABLE achievement_panel (ord INTEGER PRIMARY KEY, id INTEGER NOT NULL, " +
                "name TEXT NOT NULL, name_en TEXT, category TEXT NOT NULL, icon TEXT, " +
                "category_id INTEGER NOT NULL, grp TEXT NOT NULL, category_icon TEXT);" +
                "INSERT INTO meta VALUES ('achievements_panel', 'yes');";
            await command.ExecuteNonQueryAsync();
        }

        var cache = new Gw2Cache(_path, "en");

        Assert.False(await cache.HasAchievementCatalogueAsync());

        await cache.SaveAchievementCatalogueAsync([Entry(1, "Exotic Hunter") with { RewardItems = [67270] }]);

        Assert.Equal([67270], (await cache.GetAchievementCatalogueAsync())[0].RewardItems!);
    }

    [Fact]
    public void Each_item_is_given_by_the_first_achievement_that_gives_it()
    {
        var rewarding = AchievementSearch.Rewarding(
        [
            Entry(1, "Exotic Hunter") with { RewardItems = [67270] },
            Entry(2, "Second Giver") with { RewardItems = [67270, 80672] },
            Entry(3, "Gives Nothing")
        ]);

        Assert.Equal(1, rewarding[67270].Id);
        Assert.Equal(2, rewarding[80672].Id);
        Assert.Equal(2, rewarding.Count);
    }

    [Fact]
    public void The_catalogue_takes_rewards_from_the_API()
    {
        var groups = new[] { new AchievementGroup("56A82BB9-6B07-4AB0-89EE-E4A6D68F5C47", "General", 1, [1]) };
        var categories = new[] { new AchievementCategory(1, "Rare Collections", 1, null, [new(10)]) };
        var achievements = new Dictionary<int, Achievement>
        {
            [10] = Achievement(10, "Lion's Arch Exterminator") with
            {
                Rewards = [new AchievementReward("Item", 69887), new AchievementReward("Mastery"),
                           new AchievementReward("Coins")]
            }
        };

        var entry = Assert.Single(AchievementSearch.Build(groups, categories, achievements, null));

        Assert.Equal([69887], entry.RewardItems!);
    }

    private static readonly IReadOnlyDictionary<int, AchievementEntry> Givers = AchievementSearch.Rewarding(
    [
        Entry(2128, "Lion's Arch Exterminator") with { RewardItems = [69887] },
        Entry(1748, "Exotic Hunter") with { RewardItems = [67270] },
        Entry(2373, "A Study in Gold") with { RewardItems = [76998] },
        Entry(8780, "Gobblers and Exchanges Collector") with { RewardItems = [104963] }
    ]);

    [Fact]
    public void An_entry_some_achievement_gives_names_it_with_its_state()
    {
        var progress = new Dictionary<int, AccountAchievement>
        {
            [2128] = new(2128, 50, 50, true, 0),
            [1748] = new(1748, 12, 34, false, 0)
        };

        var unlocks = CollectionUnlocks.Find(8780, [(0, 69887), (1, 67270), (2, 81512), (3, 76998)], Givers, progress);

        Assert.Equal([0, 1, 3], unlocks.Keys.Order());
        Assert.Equal(("Reward for Lion's Arch Exterminator · done", true), (unlocks[0].Text, unlocks[0].Done));
        Assert.Equal("Reward for Exotic Hunter · 12 of 34", unlocks[1].Text);
        Assert.Equal("Reward for A Study in Gold · not started", unlocks[3].Text);
        Assert.Equal("achievement?id=1748", unlocks[1].Route);
    }

    [Fact]
    public void Without_the_progress_the_giver_is_still_named() =>
        Assert.Equal("Reward for Exotic Hunter",
            CollectionUnlocks.Find(8780, [(0, 67270)], Givers, null)[0].Text);

    [Fact]
    public void A_collection_never_gives_its_own_entry() =>
        Assert.Empty(CollectionUnlocks.Find(8780, [(0, 104963)], Givers, null));

    [Fact]
    public void An_entry_whose_giver_is_done_reads_as_received()
    {
        var unlock = new Unlock(2128, "Reward for Lion's Arch Exterminator · done", true);
        var row = new CollectionRow("Princess", "Item", false, false, ItemId: 69887, Index: 1, Unlock: unlock);

        Assert.True(row.Received);
        Assert.Equal("received", row.StatusText);
        Assert.False((row with { Done = true }).Received);
        Assert.False((row with { Unlock = unlock with { Done = false } }).Received);
    }

    // --- where it stands --------------------------------------------------

    private static readonly AchievementTier[] Ladder = [new(10, 1), new(100, 5), new(500, 10)];

    [Fact]
    public void Untouched_is_not_started_once_the_progress_was_read()
    {
        Assert.StartsWith("Not started", AchievementGuides.State(null, known: true, Ladder).Text);
        Assert.Contains("progression", AchievementGuides.State(null, known: false, Ladder).Text);
    }

    [Fact]
    public void One_still_to_be_unlocked_says_so()
    {
        Assert.StartsWith("Locked", AchievementGuides.State(null, known: true, Ladder, requiresUnlock: true).Text);
        Assert.Equal("0 of 10 · 10 to go", AchievementGuides.State(
            new AccountAchievement(1, 0, 10, false, 0, Unlocked: true), known: true, Ladder, requiresUnlock: true).Text);

        // Without the progress there is no telling; it is not called locked.
        Assert.Contains("progression", AchievementGuides.State(null, known: false, Ladder, requiresUnlock: true).Text);
    }

    [Theory]
    [InlineData(false, null, false)]   // nothing to unlock
    [InlineData(true, null, true)]     // not in the account's list: locked
    [InlineData(true, false, true)]    // said so outright
    [InlineData(true, true, false)]
    public void Locked_is_read_from_the_flag_and_the_account(bool requiresUnlock, bool? unlocked, bool locked)
    {
        var account = unlocked is null ? null : new AccountAchievement(1, 0, 5, false, 0, Unlocked: unlocked);

        Assert.Equal(locked, AchievementGuides.IsLocked(requiresUnlock, account, known: true));
    }

    [Fact]
    public void An_entry_without_the_field_is_unlocked() =>
        Assert.False(AchievementGuides.IsLocked(true, new AccountAchievement(1, 0, 5, false, 0), known: true));

    [Fact]
    public void A_locked_step_in_the_chain_says_locked()
    {
        var known = Known(Step(1, 2), Step(2) with { Flags = ["RequiresUnlock"] });

        Assert.Equal("locked", Assert.Single(
            AchievementGuides.Chain(1, [2], known, new Dictionary<int, AccountAchievement>())).Note);
    }

    [Fact]
    public void Part_done_reads_as_counts()
    {
        var (text, fraction) = AchievementGuides.State(new AccountAchievement(1, 40, 100, false, 0), true, Ladder);

        Assert.Equal("40 of 100 · 60 to go", text);
        Assert.Equal(0.4, fraction, 3);
    }

    [Fact]
    public void Tiers_passed_are_marked_reached()
    {
        var tiers = AchievementGuides.Tiers(Ladder, new AccountAchievement(1, 120, 500, false, 0));

        Assert.Equal([true, true, false], tiers.Select(tier => tier.Done));
        Assert.Equal("100 · +5 AP", tiers[1].Text);
    }

    [Fact]
    public void A_goal_is_measured_against_the_last_tier()
    {
        Assert.Equal((120, 500), AchievementGuides.Measure(new AccountAchievement(1, 120, 500, false, 0), Ladder));
        Assert.Equal((0, 500), AchievementGuides.Measure(null, Ladder));
        Assert.Equal((500, 500), AchievementGuides.Measure(new AccountAchievement(1, 0, 0, true, 0), Ladder));

        // No tiers to hand, offline: the account's own target serves.
        Assert.Equal((40, 100), AchievementGuides.Measure(new AccountAchievement(1, 40, 100, false, 0), null));
    }

    // --- what comes first -------------------------------------------------

    private static Achievement Step(int id, params int[] needs) =>
        Achievement(id, $"Step {id}") with { Prerequisites = needs };

    private static Dictionary<int, Achievement> Known(params Achievement[] all) =>
        all.ToDictionary(achievement => achievement.Id);

    private static AccountAchievement DoneOne(int id) => new(id, 1, 1, true, 0);

    [Fact]
    public void The_whole_chain_comes_first_each_step_after_what_it_needs()
    {
        // 1 needs 2 and 3; 2 needs 4; 3 needs 4 too.
        var known = Known(Step(1, 2, 3), Step(2, 4), Step(3, 4), Step(4));

        var chain = AchievementGuides.Chain(1, [2, 3], known, null);

        Assert.Equal(["Step 4", "Step 2", "Step 3"], chain.Select(line => line.Text));
        Assert.All(chain, line => Assert.Equal($"achievement?id={line.Text[5..]}", line.Route));
    }

    [Fact]
    public void The_steps_open_now_say_next()
    {
        var known = Known(Step(1, 2, 3), Step(2, 4), Step(3, 4), Step(4), Step(5));
        var progress = new Dictionary<int, AccountAchievement>
        {
            [4] = DoneOne(4),
            [3] = new(3, 2, 8, false, 0)
        };

        var chain = AchievementGuides.Chain(1, [2, 3], known, progress);

        Assert.Equal([true, false, false], chain.Select(line => line.Done));
        Assert.Equal([null, "next", "next · 2 of 8"], chain.Select(line => line.Note));
    }

    [Fact]
    public void A_step_still_waiting_on_another_is_not_next()
    {
        var known = Known(Step(1, 2), Step(2, 3), Step(3));

        var chain = AchievementGuides.Chain(1, [2], known, new Dictionary<int, AccountAchievement>());

        Assert.Equal(["next", null], chain.Select(line => line.Note));
    }

    [Fact]
    public void Without_the_progress_nothing_is_marked() =>
        Assert.All(AchievementGuides.Chain(1, [2], Known(Step(1, 2), Step(2)), null),
            line => Assert.Null(line.Note));

    [Fact]
    public void A_loop_in_the_data_ends_and_never_lists_the_achievement_itself()
    {
        var known = Known(Step(1, 2), Step(2, 3), Step(3, 2, 1));

        var chain = AchievementGuides.Chain(1, [2], known, null);

        Assert.Equal(["Step 3", "Step 2"], chain.Select(line => line.Text));
    }

    [Fact]
    public void A_step_that_could_not_be_read_still_shows_by_its_id()
    {
        var chain = AchievementGuides.Chain(1, [2], Known(Step(1, 2)), null);

        Assert.Equal("Achievement 2", Assert.Single(chain).Text);
    }

    // --- the wiki ---------------------------------------------------------

    private const string CategoryPage =
        """
        {{Achievement category infobox
        | group = General
        | id = 4
        }}
        [[Tradesman]] is an [[achievement]] category.

        {{Achievement table header}}
        {{Achievement table row
        | id = 129
        | name = Agent of Entropy
        | description = Salvage 200 items.
        }}
        {{Achievement table row
        | id = 128
        | name = Combat Mechanic
        | description = [[Upgrade]] 100 items.
        | notes = If you have a [[legendary item|legendary]], add and remove an {{item icon|Superior Rune of the Scholar}} over and over.
        | tiers = 10 Upgrades Applied;10
        100 Upgrades Applied;10
        }}
        """;

    [Fact]
    public void A_category_row_is_found_by_its_id()
    {
        var row = AchievementWiki.Row(CategoryPage, 128);

        Assert.NotNull(row);
        Assert.Equal("Combat Mechanic", row!["name"]);
        Assert.Null(AchievementWiki.Row(CategoryPage, 999));
    }

    [Fact]
    public void Wikitext_reads_as_words()
    {
        var notes = AchievementWiki.Plain(AchievementWiki.Row(CategoryPage, 128)!["notes"]);

        Assert.Equal(
            "If you have a legendary, add and remove an Superior Rune of the Scholar over and over.", notes);
    }

    private const string OwnPage =
        """
        [[File:Tower of Nightmares guide.png|thumb|Locations of the [[chest]]s.]]
        {{otheruses|the achievement}}__NOTOC__
        [[Tower of Treasures]] is an [[achievement]] that involves finding 5 '''[[Toxic Chest (achievement)|Toxic Chest]]s'''.<ref>Patch notes</ref>

        == Achievement ==
        {{Achievement box}}

        == Walkthrough ==
        {{Objectives table header|location=true}}
        {{Objectives table row|Chest 1|[[First Level]]: Up some ramps, on a wooden ledge.}}
        {{Objectives table row|Chest 2}}

        === Collection items ===
        {{collection table row | Sparking Jade Shard | Complete [[The Head of the Snake (achievements)|Head of the Snake Mastery]]. }}
        """;

    [Fact]
    public void A_page_of_its_own_opens_with_what_it_is()
    {
        Assert.Equal(
            "Tower of Treasures is an achievement that involves finding 5 Toxic Chests.",
            AchievementWiki.Intro(OwnPage));
    }

    [Fact]
    public void Walkthrough_and_collection_rows_are_steps()
    {
        Assert.Equal(
            [
                "Chest 1 — First Level: Up some ramps, on a wooden ledge.",
                "Chest 2",
                "Sparking Jade Shard — Complete Head of the Snake Mastery."
            ],
            AchievementWiki.Steps(OwnPage).Select(step => step.Line));
    }

    private const string FashionTab =
        """
        {{otheruses|the [[hero panel]] tab|the achievement|Fashion (achievement)}}
        The [[Fashion]] tab is the second tab on the left side of the [[hero panel]].

        == Notes ==
        * Changing dyes is free.
        """;

    [Fact]
    public void A_redirect_to_a_heading_the_page_lacks_gives_no_text()
    {
        // Fashion Forward redirects to "Fashion#Fashion Forward"; the page is about the tab.
        var found = AchievementWiki.Elsewhere("Fashion", FashionTab, "Fashion Forward", true, "Fashion Forward");

        Assert.False(found.HasText);
        // The wiki's search for the name instead, which lists the pages that mention it.
        Assert.Contains("search=Fashion%20Forward", found.Url);
    }

    [Fact]
    public void A_redirect_to_a_page_that_is_no_achievement_gives_no_text() =>
        Assert.False(AchievementWiki.Elsewhere("Fashion", FashionTab, null, true, "Fashion Forward").HasText);

    [Fact]
    public void A_redirect_to_an_achievement_page_reads_it()
    {
        var found = AchievementWiki.Elsewhere("Lake Doric Master", OwnPage, null, true, "Old Name");

        Assert.True(found.HasSummary);
        Assert.True(found.HasSteps);
    }

    [Theory]
    [InlineData("White Mantle Elite Guard Mask (heavy skin)", "White Mantle Elite Guard Mask")]
    [InlineData("  Sparking  Jade Shard ", "sparking jade shard")]
    public void A_wiki_row_matches_the_API_name_without_its_brackets(string wiki, string api) =>
        Assert.Equal(AchievementWiki.MatchKey(api), AchievementWiki.MatchKey(wiki));

    [Fact]
    public void A_guide_kept_before_entries_had_names_still_reads()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize(
            """{"Url":"https://wiki","Summary":"s","Notes":null,"Steps":["a — b"]}""",
            Gw2JsonContext.Default.WikiAchievement)!;

        Assert.False(old.HasSteps);
        Assert.Empty(old.Steps);
    }

    [Fact]
    public void A_redirect_to_a_heading_reads_only_that_section()
    {
        const string region =
            """
            The [[Maguuma Jungle]] is an expansive area.

            == Maguuma Explorer achievement ==
            This achievement consists of discovering all 167 areas. Commonly missed:
            * [[Caledon Forest]] – [[The Rowanwoods]]; [[Dreamdark Enclave]]
            === A sub-heading stays ===
            More.

            == Interactive map ==
            {{Interactive map|map=34}}
            """;

        var section = AchievementWiki.Section(region, "Maguuma Explorer achievement");

        Assert.NotNull(section);
        Assert.Contains("Caledon Forest", section);
        Assert.Contains("More.", section);
        Assert.DoesNotContain("Interactive map", section);
        Assert.Contains("• Caledon Forest – The Rowanwoods; Dreamdark Enclave", AchievementWiki.Plain(section));
        Assert.Null(AchievementWiki.Section(region, "Gallery"));
    }

    // --- pinned to Today --------------------------------------------------

    [Fact]
    public async Task An_achievement_is_pinned_once_and_unpinned()
    {
        var store = new GoalStore(_path);
        var version = store.Version;

        await store.PinAchievementAsync(1101, "Toxic Alliance Slayer");
        await store.PinAchievementAsync(1101, "Toxic Alliance Slayer");

        Assert.True(await store.IsAchievementPinnedAsync(1101));
        Assert.Single(await store.ListAchievementsAsync());
        Assert.True(store.Version > version);

        // Item goals live beside them, untouched.
        Assert.Empty(await store.ListAsync());

        await store.UnpinAchievementAsync(1101);

        Assert.False(await store.IsAchievementPinnedAsync(1101));
    }
}
