using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// The achievements nearest to finishing, and a search over all of them for one to aim at.
/// </summary>
public sealed partial class AchievementsViewModel(
    AchievementService achievements, AchievementCatalogue catalogue, AchievementGuideService guides,
    ApiKeySession session, INavigator navigator, TestEvidence evidence) : BaseViewModel
{
    /// <summary>
    /// How many matches are shown. "a" matches thousands; the line under the box says when this
    /// has bitten, so a missing one reads as "type more" rather than "not in the game".
    /// </summary>
    private const int MostShown = 60;

    [ObservableProperty] private string? _summary;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching))]
    private string _search = string.Empty;

    [ObservableProperty] private string _searchNote = string.Empty;

    public ObservableCollection<AchievementRow> Rows { get; } = [];

    public ObservableCollection<FoundAchievement> Results { get; } = [];

    /// <summary>Something is typed: the results take the closest list's place.</summary>
    public bool IsSearching => Search.Trim().Length > 0;

    protected override string DefaultEmptyMessage => L.T("Pull down to see what you are closest to.");

    private CancellationTokenSource? _searching;

    [RelayCommand]
    public Task RefreshAsync() => RunAsync(async ct =>
    {
        Rows.Clear();
        Summary = null;

        await session.EnsureRestoredAsync(ct);

        if (!session.IsAuthenticated)
        {
            Notice = L.T("Add your API key under Settings to see your achievements.");
            return;
        }

        if (!session.HasPermission(Gw2Permissions.Progression))
        {
            Notice = L.T("This key has no 'progression' permission. Create a new key that includes it.");
            return;
        }

        Notice = null;

        var view = await achievements.GetAsync(ct);

        foreach (var row in view.Rows)
            Rows.Add(row);

        Summary = view.Summary;

        // The summary is the whole answer when there is nothing part-finished to list.
        if (!view.HasAny) Notice = view.Summary;
    });

    /// <summary>
    /// Searches as the name is typed. Kept out of <see cref="RunAsync"/> on purpose: that cancels
    /// whatever ran before, and a keystroke must not cancel the closest list loading beside it.
    /// </summary>
    partial void OnSearchChanged(string value) => _ = SearchAsync(value);

    private async Task SearchAsync(string term)
    {
        if (_searching is { } previous) await previous.CancelAsync();
        _searching?.Dispose();
        _searching = new CancellationTokenSource();
        var ct = _searching.Token;

        try
        {
            if (term.Trim().Length == 0)
            {
                Results.Clear();
                SearchNote = string.Empty;
                return;
            }

            // A short pause, so a name typed quickly is one search and not seven.
            await Task.Delay(250, ct);

            var found = await AchievementReading.ReadAsync(
                catalogue, token => catalogue.SearchAsync(term, token),
                text => SearchNote = text ?? string.Empty, ct);

            var rows = await guides.FindAsync(found.Take(MostShown).ToList(), ct);

            if (ct.IsCancellationRequested) return;

            Results.Clear();
            foreach (var row in rows) Results.Add(row);

            if (rows.Count > 0) evidence.Saw("achievement-search");

            SearchNote = catalogue.Note ?? found.Count switch
            {
                0 => L.T("No achievement by that name. Dailies and historical ones are not listed."),
                > MostShown => L.F("{0} match — showing the first {1}. Type more of the name.", found.Count, MostShown),
                1 => L.T("1 achievement."),
                _ => L.F("{0} achievements.", found.Count)
            };
        }
        catch (OperationCanceledException)
        {
            // A newer keystroke took over.
        }
        catch (Exception ex)
        {
            SearchNote = ex is Gw2ApiException api ? Describe(api) : ex.Message;
        }
    }

    /// <summary>Opens an achievement's guide: where it stands, what it takes, and what the wiki says.</summary>
    [RelayCommand]
    public Task OpenAsync(AchievementRow? row) =>
        row is null ? Task.CompletedTask : navigator.GoToAsync($"achievement?id={row.Id}");

    /// <summary>The game's panel, heading by heading, for when the goal has no name yet.</summary>
    [RelayCommand]
    public Task BrowseAsync() => navigator.GoToAsync("achievement-categories");

    /// <summary>
    /// Gobblers and Exchanges Collector: the game's own list of material converters and portable
    /// exchanges, each saying how it is unlocked. It sits under Rare Collections with a name
    /// nobody searches for, so it has a door of its own.
    /// </summary>
    public const int ConvertersCollection = 8780;

    [RelayCommand]
    public Task ConvertersAsync() => navigator.GoToAsync($"collection?id={ConvertersCollection}");

    /// <summary>The skyscale's two ways in, which the API does not link up; see <see cref="UnlockGuides"/>.</summary>
    [RelayCommand]
    public Task SkyscaleAsync() => navigator.GoToAsync("unlock-guide?key=skyscale");

    [RelayCommand]
    public Task GriffonAsync() => navigator.GoToAsync("unlock-guide?key=griffon");

    [RelayCommand]
    public Task VisionAsync() => navigator.GoToAsync("unlock-guide?key=vision");

    [RelayCommand]
    public Task AuroraAsync() => navigator.GoToAsync("unlock-guide?key=aurora");

    [RelayCommand]
    public Task SiegeTurtleAsync() => navigator.GoToAsync("unlock-guide?key=turtle");

    [RelayCommand]
    public Task MonumentsAsync() => navigator.GoToAsync("monuments");

    [RelayCommand]
    public Task OpenFoundAsync(FoundAchievement? found) =>
        found is null ? Task.CompletedTask : navigator.GoToAsync($"achievement?id={found.Id}");
}
