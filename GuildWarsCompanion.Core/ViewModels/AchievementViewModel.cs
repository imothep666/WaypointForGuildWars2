using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Data;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// One achievement as a goal: where the account stands, the tiers, what it pays, what has to come
/// first, and the wiki's guide to doing it. Pinned, it is on Today with the item goals.
/// </summary>
public sealed partial class AchievementViewModel(
    AchievementGuideService guides, AchievementWiki wiki, GoalStore goals,
    INavigator navigator, ISystemActions system, TestEvidence evidence) : BaseViewModel, IQueryTarget
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGuide))]
    [NotifyPropertyChangedFor(nameof(Title))]
    private AchievementGuide? _guide;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWikiText))]
    [NotifyPropertyChangedFor(nameof(WikiNote))]
    private WikiAchievement? _wikiGuide;

    [ObservableProperty] private bool _isWikiLoading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GoalLabel))]
    private bool _isGoal;

    public bool HasGuide => Guide is not null;

    public string? Title => Guide?.Name;

    public string GoalLabel => IsGoal ? L.T("UNPIN GOAL") : L.T("PIN AS GOAL");

    public bool HasWikiText => WikiGuide?.HasText == true;

    /// <summary>What sits above the wiki button when the wiki had nothing to show here.</summary>
    public string WikiNote => IsWikiLoading
        ? L.T("Reading the wiki…")
        : WikiGuide is null
            ? L.T("The wiki could not be reached, and nothing was kept from an earlier visit.")
            : WikiGuide.HasText
                ? L.T("From the Guild Wars 2 Wiki, in English.")
                : L.T("The wiki has no guide text for this one — the page itself may still help.");

    partial void OnIsWikiLoadingChanged(bool value) => OnPropertyChanged(nameof(WikiNote));

    private int _id;

    public void ApplyQuery(IDictionary<string, object> query)
    {
        if (RouteQuery.Int(query, "id") is not { } id) return;

        _id = id;
        _ = LoadAsync();
    }

    protected override string DefaultEmptyMessage => L.T("No such achievement.");

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async ct =>
    {
        var guide = await guides.GetAsync(_id, ct);

        if (guide is null)
        {
            Notice = L.T("The API does not know this achievement any more.");
            return;
        }

        // The wiki is slower and elsewhere; the page is drawn without waiting for it, saying so.
        IsWikiLoading = true;
        Guide = guide;
        IsGoal = await goals.IsAchievementPinnedAsync(guide.Id, ct);

        try
        {
            WikiGuide = await wiki.GetAsync(guide.Id, guide.EnglishName, ct);

            if (WikiGuide?.HasText == true) evidence.Saw("achievement-wiki");
        }
        finally
        {
            IsWikiLoading = false;
        }
    });

    /// <summary>Pins the achievement to Today as a goal, or takes it off.</summary>
    [RelayCommand]
    public async Task ToggleGoalAsync()
    {
        if (Guide is not { } guide) return;

        if (IsGoal)
            await goals.UnpinAchievementAsync(guide.Id);
        else
            await goals.PinAchievementAsync(guide.Id, guide.Name);

        IsGoal = !IsGoal;
    }

    /// <summary>The collection's checklist: every entry, what is still missing first.</summary>
    [RelayCommand]
    public Task OpenChecklistAsync() =>
        Guide is { HasChecklist: true } guide ? navigator.GoToAsync($"collection?id={guide.Id}") : Task.CompletedTask;

    /// <summary>A reward's item page, or an achievement that has to come first.</summary>
    [RelayCommand]
    public Task OpenLineAsync(GoalLine? line) =>
        line?.Route is { } route ? navigator.GoToAsync(route) : Task.CompletedTask;

    [RelayCommand]
    public async Task OpenWikiAsync()
    {
        if (Guide is not { } guide) return;

        try
        {
            await system.OpenLinkAsync(WikiGuide?.Url ?? Wiki.UrlFor(guide.EnglishName));
        }
        catch (Exception ex)
        {
            ErrorMessage = L.F("Could not open the wiki: {0}", ex.Message);
        }
    }
}
