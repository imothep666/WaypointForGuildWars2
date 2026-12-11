using Avalonia.Controls;
using Avalonia.Interactivity;

using GuildWarsCompanion.Ava.Shell;
using GuildWarsCompanion.Services;
using GuildWarsCompanion.ViewModels;

namespace GuildWarsCompanion.Ava.Views;

public partial class AchievementCategoryView : PageView
{
    public AchievementCategoryView() => InitializeComponent();

    private AchievementCategoryViewModel ViewModel => (AchievementCategoryViewModel)DataContext!;

    public override bool CanRefresh => true;

    public override Task RefreshAsync() => ViewModel.LoadAsync();

    private void OnFoundClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is FoundAchievement found) ViewModel.OpenCommand.Execute(found);
    }
}
