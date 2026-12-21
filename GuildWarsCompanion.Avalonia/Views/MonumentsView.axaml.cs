using Avalonia.Controls;
using Avalonia.Interactivity;

using GuildWarsCompanion.Ava.Shell;
using GuildWarsCompanion.Services;
using GuildWarsCompanion.ViewModels;

namespace GuildWarsCompanion.Ava.Views;

public partial class MonumentsView : PageView
{
    public MonumentsView() => InitializeComponent();

    private MonumentsViewModel ViewModel => (MonumentsViewModel)DataContext!;

    public override bool CanRefresh => true;

    public override Task RefreshAsync() => ViewModel.LoadAsync();

    public override async void OnAppearing()
    {
        if (ViewModel.Tracks.Count == 0) await ViewModel.LoadAsync();
    }

    private void OnTrackClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MonumentTrack track) ViewModel.OpenCommand.Execute(track.Route);
    }

    private void OnObjectiveClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is MonumentObjective objective)
            ViewModel.OpenCommand.Execute(objective.Route);
    }
}
