namespace GuildWarsCompanion.Services;

/// <summary>
/// One thing in the home instance, and whether it is there yet.
///
/// Deliberately free of anything that needs the UI framework, so the logic below is tested on
/// its own terms rather than through a screen. The colour lives on the row that wraps this.
/// </summary>
public sealed record HomeThing(string Name, string Detail, bool Unlocked)
{
    public bool HasDetail => Detail.Length > 0;
}

/// <summary>
/// The home instance: gathering nodes and cats.
///
/// Unusually cheap for what it gives. Both catalogues are small — 57 nodes, 35 cats — and the
/// account side is one short array each. The node ids are English slugs, so a node is named by
/// the item that unlocks it, which the API names in the phone's language.
///
/// The answer is deliberately two-sided. What is missing is a shopping list, since almost
/// every node is bought; what is present is a daily gathering round. A single count would
/// serve neither.
/// </summary>
public static class HomeInstance
{
    /// <summary>
    /// The item that unlocks each node, from the wiki's Home instance table (its rows carry the
    /// API's node ids). The garden plots are left out: two share one deed, so they are numbered
    /// instead. A node added by a later release keeps its slug's words until it is listed here.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int> NodeItems = new Dictionary<string, int>
    {
        ["advanced_cloth_rack"] = 81853,
        ["advanced_leather_rack"] = 81852,
        ["airship_cargo"] = 78468,
        ["ancient_wood_node"] = 68091,
        ["aurilium_node"] = 73798,
        ["bandit_chest"] = 68495,
        ["basic_cloth_rack"] = 67842,
        ["basic_harvesting_nodes"] = 67290,
        ["basic_leather_rack"] = 78019,
        ["basic_lumber_nodes"] = 66769,
        ["basic_ore_nodes"] = 44884,
        ["bauble_gathering_system"] = 87324,
        ["black_lion_expedition_board"] = 88979,
        ["black_lion_expedition_board_s4"] = 91060,
        ["black_lion_hunters_board"] = 81594,
        ["black_lion_industry_board"] = 92427,
        ["bloodstone_crystals"] = 79217,
        ["bound_hatched_chili_pepper_node"] = 92035,
        ["brandstone_node"] = 86297,
        ["candy_corn_node"] = 48804,
        ["commemorative_dragon_pinata"] = 93686,
        ["crystallized_supply_cache"] = 78549,
        ["difluorite_crystal_cluster_node"] = 87132,
        ["dragon_crystal"] = 89786,
        ["elder_wood_node"] = 68090,
        ["enchanted_treasure_chest"] = 67234,
        ["eternal_ice_shard_node"] = 92361,
        ["exalted_chest"] = 78582,
        ["flaxseed_node"] = 79063,
        ["ghost_pepper_node"] = 68093,
        ["hard_wood_node"] = 79085,
        ["iron_ore_node"] = 79260,
        ["jade_fragment"] = 80450,
        ["king_sized_candy_corn"] = 79646,
        ["kournan_supply_cache"] = 87889,
        ["krait_obelisk"] = 48875,
        ["lotus_node"] = 68096,
        ["mistborn_mote"] = 90773,
        ["mistonium_node"] = 88828,
        ["mithril_ore_node"] = 68098,
        ["omnomberry_node"] = 68089,
        ["orichalcum_ore_node"] = 68094,
        ["orrian_oyster_node"] = 81696,
        ["orrian_truffle_node"] = 68095,
        ["petrified_stump"] = 79898,
        ["platinum_ore_node"] = 68097,
        ["primordial_orchid"] = 81115,
        ["prismaticite_node"] = 94286,
        ["quartz_node"] = 43902,
        ["salvage_pile"] = 93503,
        ["snow_truffle_node"] = 68092,
        ["sprocket_generator"] = 49825,
        ["winterberry_bush"] = 79903,
        ["wintersday_tree"] = 68367,
    };

    /// <summary>
    /// A node as the game names it in the phone's language: by its unlock item, a garden plot by
    /// its number, and anything else by its slug.
    /// </summary>
    public static string NodeName(string id, IReadOnlyDictionary<int, string> itemNames)
    {
        if (id.StartsWith("garden_plot_", StringComparison.Ordinal) &&
            int.TryParse(id["garden_plot_".Length..], out var plot))
            return L.F("Garden plot {0}", plot);

        return NodeItems.TryGetValue(id, out var item) && itemNames.GetValueOrDefault(item) is { } name
            ? name
            : NodeName(id);
    }

    /// <summary>
    /// A node's name, with the trailing "node" dropped — under a heading that already says
    /// nodes, "Elder Wood Node" is a stutter — and numbered plots read as plain numbers
    /// rather than as "01".
    /// </summary>
    public static string NodeName(string id)
    {
        var words = id.Split('_', StringSplitOptions.RemoveEmptyEntries)
            .Where((word, index) => !(index > 0 && word.Equals("node", StringComparison.OrdinalIgnoreCase)))
            .Select(word => word.Length > 1 && word.All(char.IsDigit)
                ? int.Parse(word).ToString()
                : word);

        return Ids.ToDisplayName(string.Join('_', words));
    }

    /// <summary>
    /// What a cat wants. The API never names the cats — it gives only the hint, which is the
    /// food you leave out — so the hint is the whole answer rather than a clue to it.
    /// </summary>
    public static string CatLure(string? hint) =>
        string.IsNullOrWhiteSpace(hint) ? L.T("Unknown") : Ids.ToDisplayName(hint);

    /// <summary>
    /// Everything in the catalogue, what is missing first, each side keeping the order the
    /// catalogue gave — which is alphabetical for nodes and release order for cats.
    /// </summary>
    public static IReadOnlyList<HomeThing> Checklist(
        IEnumerable<(string Id, string Name, string Detail)> all, IEnumerable<string>? unlocked)
    {
        var have = (unlocked ?? []).ToHashSet(StringComparer.OrdinalIgnoreCase);

        return all
            .Select(thing => new HomeThing(thing.Name, thing.Detail, have.Contains(thing.Id)))
            .OrderBy(thing => thing.Unlocked)
            .ToList();
    }

    /// <summary>
    /// "45 of 57 nodes · 12 still to unlock", or the whole of it when there is nothing left.
    ///
    /// The remainder is the point of the line, so it is said as a number rather than left to
    /// be worked out from the other two.
    ///
    /// <paramref name="unlocked"/> is null when the account side could not be read — a key
    /// without the scopes, or a request that failed. That is not the same as owning none of
    /// them, and printing "0 of 57" for it would report an empty home instance to someone
    /// whose instance is full.
    /// </summary>
    public static string Summarise(int total, int? unlocked, string what)
    {
        if (total <= 0) return string.Empty;

        if (unlocked is not { } have) return L.F("{0:N0} {1} in the game", total, what);

        var missing = Math.Max(0, total - have);

        return missing == 0
            ? L.F("All {0:N0} {1}", total, what)
            : L.F("{0:N0} of {1:N0} {2} · {3:N0} still to unlock", have, total, what, missing);
    }
}
