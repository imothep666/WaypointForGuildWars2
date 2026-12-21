using GuildWarsCompanion.Ava.Shell;
using Avalonia.Controls;
using Avalonia.Interactivity;
using GuildWarsCompanion.Services;
using GuildWarsCompanion.ViewModels;

namespace GuildWarsCompanion.Ava.Views;

public partial class StandingView : PageView
{
    public StandingView() => InitializeComponent();

    private StandingViewModel ViewModel => (StandingViewModel)DataContext!;

    public override bool CanRefresh => true;

    private void OnKeyUnlockClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is KeyUnlock { GuideKey: { } key }) ViewModel.OpenGuideCommand.Execute(key);
    }

    public override Task RefreshAsync() => ViewModel.RefreshAsync();

    public override async void OnAppearing()
    {
        if (ViewModel.Rows.Count == 0) await ViewModel.RefreshAsync();
    }
}
