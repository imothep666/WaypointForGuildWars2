using Avalonia.Controls;
using Avalonia.Interactivity;

using GuildWarsCompanion.Ava.Shell;
using GuildWarsCompanion.Services;
using GuildWarsCompanion.ViewModels;

namespace GuildWarsCompanion.Ava.Views;

public partial class UnlockGuideView : PageView
{
    public UnlockGuideView() => InitializeComponent();

    private UnlockGuideViewModel ViewModel => (UnlockGuideViewModel)DataContext!;

    public override bool CanRefresh => true;

    public override Task RefreshAsync() => ViewModel.LoadAsync();

    private void OnLineClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is GoalLine line) ViewModel.OpenLineCommand.Execute(line);
    }

    private void OnHeadingClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is UnlockStageView { Heading: { } heading })
            ViewModel.OpenLineCommand.Execute(heading);
    }
}
