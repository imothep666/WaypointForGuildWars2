using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// One collection achievement's checklist, opened from the achievements list.
/// </summary>
public sealed partial class CollectionViewModel(
    AchievementService achievements, INavigator navigator, ISystemActions system, TestEvidence evidence,
    MarkerStore markers, CollectionHunt hunt, CompassTargets targets, MapViewModel map)
    : BaseViewModel, IQueryTarget
{
    [ObservableProperty] private string? _title;
    [ObservableProperty] private string? _requirement;
    [ObservableProperty] private string? _summary;
    [ObservableProperty] private string? _footnote;

    /// <summary>How many of the missing entries a marker pack places, and on which maps; or, with
    /// packs that were read before places were kept, how to get them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlacesLine))]
    private string? _placesLine;

    public bool HasPlacesLine => !string.IsNullOrWhiteSpace(PlacesLine);

    /// <summary>The map to open: the one with the most still to find. Null when no pack places any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlaces))]
    [NotifyCanExecuteChangedFor(nameof(ShowOnMapCommand))]
    private MapInfo? _placesMap;

    public bool HasPlaces => PlacesMap is not null;

    public ObservableCollection<CollectionRow> Rows { get; } = [];

    private int _id;

    public int AchievementId
    {
        get => _id;
        set
        {
            _id = value;
            _ = LoadAsync();
        }
    }

    public void ApplyQuery(IDictionary<string, object> query)
    {
        if (RouteQuery.Int(query, "id") is { } id) AchievementId = id;
    }

    protected override string DefaultEmptyMessage => L.T("Nothing to list for this achievement.");

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async ct =>
    {
        Rows.Clear();
        PlacesLine = null;
        PlacesMap = null;

        var view = await achievements.GetCollectionAsync(_id, ct);

        if (view is null)
        {
            Notice = L.T("This achievement has no checklist — it counts progress rather than " +
                         "listing what to collect.");
            return;
        }

        Title = view.Name;
        Requirement = view.Requirement;
        Summary = view.Summary;
        Footnote = view.Note;

        foreach (var row in view.Rows)
            Rows.Add(row);

        await PlaceAsync(ct);

        // Where each one comes from is on the wiki, slower and elsewhere: the list is drawn first,
        // and the rows the wiki speaks to gain a line when it answers.
        var how = await achievements.HowToGetAsync(_id, ct);

        // The game's own word comes first, being in the phone's language; the wiki fills the rest.
        for (var i = 0; i < Rows.Count; i++)
            if (!Rows[i].HasHow && how.TryGetValue(Rows[i].Index, out var text))
                Rows[i] = Rows[i] with { How = text };

        if (how.Count > 0) evidence.Saw("collection-how");

        // What gives each item, read from every achievement once: slower again the first time.
        var unlocks = await achievements.UnlocksAsync(_id, Rows, ct);

        for (var i = 0; i < Rows.Count; i++)
            if (unlocks.TryGetValue(Rows[i].Index, out var unlock))
                Rows[i] = Rows[i] with { Unlock = unlock };

        if (unlocks.Count > 0) evidence.Saw("collection-unlocks");
    });

    /// <summary>How many maps the line names. Skyscale Lost is spread over seventeen.</summary>
    private const int MostMapsNamed = 4;

    /// <summary>
    /// Finds which of the missing entries the marker packs place. Local work but for the maps'
    /// names, which are asked for once and then stored.
    /// </summary>
    private async Task PlaceAsync(CancellationToken ct)
    {
        var missing = Rows.Where(row => !row.Done).Select(row => row.Index).ToHashSet();

        if (missing.Count == 0) return;

        var places = markers.Places(_id).Where(place => missing.Contains(place.Bit)).ToList();

        if (places.Count == 0)
        {
            if (markers.HasUnreadPlaces)
                PlacesLine = L.T("Your marker packs may know where these are. Tap UPDATE ALL under Settings › Data once " +
                                 "to read them for it.");
            return;
        }

        var maps = places.GroupBy(place => place.MapId)
            .Select(group => (Map: group.Key, Count: group.Select(place => place.Bit).Distinct().Count()))
            .OrderByDescending(entry => entry.Count)
            .ToList();

        var named = new List<string>();
        MapInfo? first = null;

        foreach (var (id, count) in maps.Take(MostMapsNamed))
            try
            {
                var info = await targets.InfoAsync(id, ct);

                first ??= info;
                named.Add($"{info.Name} ({count})");
            }
            catch (Gw2ApiException)
            {
                // No connection, and a map never seen: it cannot be opened either.
            }

        if (first is null) return;

        if (maps.Count > named.Count) named.Add("…");

        PlacesLine = L.F("{0} of the {1} still missing can be shown on the map: {2}",
            places.Select(place => place.Bit).Distinct().Count(), missing.Count, string.Join(", ", named));
        PlacesMap = first;
    }

    /// <summary>
    /// Puts the missing entries on the map and the compass and opens the map. With a game running,
    /// the nearest becomes the objective, and the next one after it once it is reached.
    /// </summary>
    [RelayCommand(CanExecute = nameof(HasPlaces))]
    public async Task ShowOnMapAsync()
    {
        if (PlacesMap is not { } place) return;

        hunt.Start(_id, Title ?? string.Empty,
            Rows.Where(row => !row.Done).ToDictionary(row => row.Index, row => row.Name), Rows.Count);

        evidence.Saw("collection-map");

        // Before the navigation, as the map picker does it, so the load is under way when it appears.
        map.Pin(place.Id, place.Name);

        await navigator.GoToAsync("//map");
    }

    /// <summary>The achievement that gives an entry, opened as a guide with its whole chain.</summary>
    [RelayCommand]
    public Task OpenUnlockAsync(CollectionRow? row) =>
        row?.Unlock is { } unlock ? navigator.GoToAsync(unlock.Route) : Task.CompletedTask;

    /// <summary>
    /// Opens an entry. Items have a page in the app worth landing on first — what it is, where
    /// yours are, what it crafts into — and it carries its own wiki button. A skin, a miniature
    /// or a map step has none of that here, so those go straight to the wiki, which is where
    /// the only remaining question — where do I get it — is answered.
    /// </summary>
    [RelayCommand]
    public async Task OpenAsync(CollectionRow? row)
    {
        if (row is null) return;

        if (row.HasItemPage)
        {
            await navigator.GoToAsync($"item?id={row.ItemId}");
            return;
        }

        try
        {
            await system.OpenLinkAsync(row.WikiUrl);
        }
        catch (Exception ex)
        {
            // A phone with no browser is unlikely, but silence would look like a dead row.
            ErrorMessage = L.F("Could not open the wiki: {0}", ex.Message);
        }
    }
}
