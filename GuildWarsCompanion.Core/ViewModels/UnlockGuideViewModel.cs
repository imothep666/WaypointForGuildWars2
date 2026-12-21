using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// Something the game unlocks by a long way round, the skyscale first: each way in, stage by
/// stage, with where the account stands and what comes next.
/// </summary>
public sealed partial class UnlockGuideViewModel(
    UnlockGuideService guides, INavigator navigator, ISystemActions system, TestEvidence evidence)
    : BaseViewModel, IQueryTarget
{
    [ObservableProperty] private string? _title;
    [ObservableProperty] private UnlockGuideView? _guide;

    public ObservableCollection<UnlockPathView> Paths { get; } = [];

    private UnlockGuide? _definition;

    public void ApplyQuery(IDictionary<string, object> query)
    {
        _definition = UnlockGuides.ByKey(RouteQuery.Text(query, "key"));
        Title = _definition?.Name;
        _ = LoadAsync();
    }

    protected override string DefaultEmptyMessage => L.T("Nothing to show for this unlock.");

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async ct =>
    {
        if (_definition is not { } definition) return;

        var guide = await guides.GetAsync(definition, ct);

        Guide = guide;
        Paths.Clear();
        foreach (var path in guide.Paths) Paths.Add(path);

        evidence.Saw($"unlock-{definition.Key}");
    });

    [RelayCommand]
    public Task OpenLineAsync(GoalLine? line) =>
        line?.Route is { } route ? navigator.GoToAsync(route) : Task.CompletedTask;

    [RelayCommand]
    public async Task OpenWikiAsync()
    {
        if (_definition is not { } definition) return;

        try
        {
            await system.OpenLinkAsync(Wiki.UrlFor(definition.WikiPage));
        }
        catch (Exception ex)
        {
            ErrorMessage = L.F("Could not open the wiki: {0}", ex.Message);
        }
    }
}
