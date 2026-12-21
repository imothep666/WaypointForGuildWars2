using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

using GuildWarsCompanion.Ava.Shell;
using GuildWarsCompanion.Services;
using GuildWarsCompanion.ViewModels;

namespace GuildWarsCompanion.Ava.Views;

public partial class WalletView : PageView
{
    public WalletView() => InitializeComponent();

    private WalletViewModel ViewModel => (WalletViewModel)DataContext!;

    public override bool CanRefresh => true;

    public override Task RefreshAsync() => ViewModel.RefreshAsync();

    public override async void OnAppearing()
    {
        if (ViewModel.Currencies.Count == 0) await ViewModel.RefreshAsync();
    }

    private void OnCurrencyClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is WalletRow row) ViewModel.OpenCurrencyCommand.Execute(row.CurrencyId);
    }

    private async void OnCoinTapped(object? sender, TappedEventArgs e) => await ViewModel.OpenCoinAsync();
}
