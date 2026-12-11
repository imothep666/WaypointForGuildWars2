using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// One category of the achievement panel: every achievement under it, in the game's order, each
/// with how far along it is. Each opens its guide, to pin as a goal.
/// </summary>
public sealed partial class AchievementCategoryViewModel(
    AchievementCatalogue catalogue, AchievementGuideService guides, INavigator navigator)
    : BaseViewModel, IQueryTarget
{
    public ObservableCollection<FoundAchievement> Rows { get; } = [];

    [ObservableProperty] private string? _title;

    [ObservableProperty] private string? _summary;

    [ObservableProperty] private string? _reading;

    protected override string DefaultEmptyMessage => L.T("Nothing under this heading.");

    private int _id;

    public void ApplyQuery(IDictionary<string, object> query)
    {
        if (RouteQuery.Int(query, "id") is not { } id) return;

        _id = id;
        _ = LoadAsync();
    }

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async ct =>
    {
        var category = await AchievementReading.ReadAsync(
            catalogue, token => catalogue.CategoryAsync(_id, token), text => Reading = text, ct);

        if (category is null)
        {
            Notice = catalogue.Note ?? L.T("The game no longer lists this category.");
            return;
        }

        Title = category.Name;

        var rows = await guides.FindAsync(category.Entries, ct, withCategory: false);

        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);

        // Without the account's progress every row is blank under its name; then say only how many.
        Summary = rows.All(row => row.Under.Length == 0)
            ? rows.Count == 1 ? L.T("1 achievement") : L.F("{0:N0} achievements", rows.Count)
            : L.F("{0:N0} of {1:N0} done", rows.Count(row => row.Done), rows.Count);
    });

    [RelayCommand]
    public Task OpenAsync(FoundAchievement? found) =>
        found is null ? Task.CompletedTask : navigator.GoToAsync($"achievement?id={found.Id}");
}
