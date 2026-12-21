using Avalonia.Controls;
using Avalonia.Interactivity;

using GuildWarsCompanion.Ava.Shell;
using GuildWarsCompanion.Services;
using GuildWarsCompanion.ViewModels;

namespace GuildWarsCompanion.Ava.Views;

public partial class CurrencyView : PageView
{
    public CurrencyView() => InitializeComponent();

    private CurrencyViewModel ViewModel => (CurrencyViewModel)DataContext!;

    public override bool CanRefresh => true;

    public override Task RefreshAsync() => ViewModel.LoadAsync();

    private void OnSessionClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CurrencySession played) ViewModel.OpenSessionCommand.Execute(played);
    }
}
