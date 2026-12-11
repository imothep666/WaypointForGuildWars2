using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// The game's achievement panel, to browse rather than search: its groups, the categories under
/// each, and how much of each is done. For when the name of the goal is not yet known.
/// </summary>
public sealed partial class AchievementCategoriesViewModel(
    AchievementCatalogue catalogue, AchievementGuideService guides, INavigator navigator,
    TestEvidence evidence) : BaseViewModel
{
    public ObservableCollection<CategoryGroup> Groups { get; } = [];

    /// <summary>The first time, reading every achievement takes a while; this says how far it is.</summary>
    [ObservableProperty] private string? _reading;

    protected override string DefaultEmptyMessage => L.T("Pull down to read the achievement panel.");

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async ct =>
    {
        var panel = await AchievementReading.ReadAsync(catalogue, catalogue.PanelAsync, text => Reading = text, ct);
        var groups = await guides.BrowseAsync(panel, ct);

        Groups.Clear();
        foreach (var group in groups) Groups.Add(group);

        Notice = groups.Count == 0 ? catalogue.Note ?? L.T("The achievement panel could not be read.") : null;

        if (groups.Count > 0) evidence.Saw("achievement-browse");
    });

    [RelayCommand]
    public Task OpenAsync(CategoryRow? row) =>
        row is null ? Task.CompletedTask : navigator.GoToAsync($"achievement-category?id={row.Id}");
}

/// <summary>
/// The wait for the catalogue, put into words as it goes. Shared by the screens that start it.
/// </summary>
internal static class AchievementReading
{
    /// <summary>
    /// Runs <paramref name="read"/>, telling <paramref name="say"/> how far the first fill has got
    /// and clearing it once done. Call from the screen's thread: the reports come back to it.
    /// </summary>
    public static async Task<T> ReadAsync<T>(
        AchievementCatalogue catalogue, Func<CancellationToken, Task<T>> read, Action<string?> say,
        CancellationToken ct)
    {
        var progress = new Progress<(int Done, int Total)>(step =>
        {
            if (!ct.IsCancellationRequested && !catalogue.IsLoaded)
                say(L.F("Reading every achievement once — {0} of {1}…", step.Done, step.Total));
        });

        void Report() => ((IProgress<(int, int)>)progress).Report(catalogue.Progress);

        if (!catalogue.IsLoaded) say(L.T("Reading every achievement once…"));

        catalogue.ProgressChanged += Report;
        try
        {
            return await read(ct);
        }
        finally
        {
            catalogue.ProgressChanged -= Report;

            // A cancelled read leaves the words to whichever read replaced it.
            if (!ct.IsCancellationRequested) say(null);
        }
    }
}
