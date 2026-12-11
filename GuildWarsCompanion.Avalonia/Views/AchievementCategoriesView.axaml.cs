using Avalonia.Controls;
using Avalonia.Interactivity;

using GuildWarsCompanion.Ava.Shell;
using GuildWarsCompanion.Services;
using GuildWarsCompanion.ViewModels;

namespace GuildWarsCompanion.Ava.Views;

public partial class AchievementCategoriesView : PageView
{
    public AchievementCategoriesView() => InitializeComponent();

    private AchievementCategoriesViewModel ViewModel => (AchievementCategoriesViewModel)DataContext!;

    public override bool CanRefresh => true;

    public override Task RefreshAsync() => ViewModel.LoadAsync();

    public override async void OnAppearing()
    {
        if (ViewModel.Groups.Count == 0) await ViewModel.LoadAsync();
    }

    private void OnCategoryClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is CategoryRow row) ViewModel.OpenCommand.Execute(row);
    }
}
