using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GuildWarsCompanion.Gw2;
using GuildWarsCompanion.Host;
using GuildWarsCompanion.Services;

namespace GuildWarsCompanion.ViewModels;

/// <summary>
/// The Hall of Monuments: the hall's tracks with their next tier, each objective category with
/// the objectives still open, the original game's hall in points, and the hall's token.
/// </summary>
public sealed partial class MonumentsViewModel(
    HallOfMonumentsService hall, AccountDataService account, INavigator navigator, TestEvidence evidence)
    : BaseViewModel
{
    public const int MonumentalToken = 84;

    public ObservableCollection<MonumentTrack> Tracks { get; } = [];

    public ObservableCollection<MonumentCategory> Categories { get; } = [];

    [ObservableProperty] private MonumentLegacy? _legacy;
    [ObservableProperty] private WalletRow? _token;

    /// <summary>Whether the hall has been read, which hides the waiting line.</summary>
    [ObservableProperty] private bool _isRead;

    public bool HasLegacy => Legacy is not null;

    public bool HasToken => Token is not null;

    partial void OnLegacyChanged(MonumentLegacy? value) => OnPropertyChanged(nameof(HasLegacy));

    partial void OnTokenChanged(WalletRow? value) => OnPropertyChanged(nameof(HasToken));

    protected override string DefaultEmptyMessage => L.T("The Hall of Monuments could not be read.");

    [RelayCommand]
    public Task LoadAsync() => RunAsync(async ct =>
    {
        var (view, progressRead) = await hall.GetAsync(ct);

        Tracks.Clear();
        foreach (var track in view.Tracks) Tracks.Add(track);
        Categories.Clear();
        foreach (var category in view.Categories) Categories.Add(category);
        Legacy = view.Legacy;
        IsRead = view.Tracks.Count > 0 || view.Categories.Count > 0;

        Notice = progressRead
            ? null
            : L.T("Progress needs an API key with the 'progression' permission.");

        try
        {
            Token = (await account.GetWalletAsync([MonumentalToken], ct)).Value
                .FirstOrDefault(row => row.CurrencyId == MonumentalToken);
        }
        catch (Gw2ApiException)
        {
            // The hall reads without the wallet; the token line just stays away.
            Token = null;
        }

        if (view.Tracks.Count > 0 && progressRead) evidence.Saw("monuments");
    });

    [RelayCommand]
    public Task OpenAsync(string? route) =>
        route is null ? Task.CompletedTask : navigator.GoToAsync(route);

    [RelayCommand]
    public Task OpenTokenAsync() => navigator.GoToAsync($"currency?id={MonumentalToken}");
}
