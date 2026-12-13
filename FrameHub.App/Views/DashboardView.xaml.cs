using System.Windows;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace FrameHub.App.Views;

public partial class DashboardView : WpfUserControl
{
    public DashboardView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateLayoutForSize();
    }

    /// <summary>
    /// Narrow views stack the two columns; short views keep the game, the numbers and the activity
    /// and drop the pictures and the chart. Nothing that can be acted on is removed.
    /// </summary>
    private void UpdateLayoutForSize()
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;

        UpdateColumns(single: ActualWidth < 700);
        UpdateDensity(isShort: ActualHeight < 420, compact: ActualHeight < 660);
    }

    private void UpdateColumns(bool single)
    {
        MainGrid.ColumnDefinitions[1].Width = new GridLength(single ? 0 : 14);
        MainGrid.ColumnDefinitions[2].Width = single ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        System.Windows.Controls.Grid.SetColumn(RightStack, single ? 0 : 2);
        System.Windows.Controls.Grid.SetRow(RightStack, single ? 1 : 0);
    }

    private void UpdateHeroSpacing(bool isShort)
    {
        Resources["DashboardHeroPadding"] = isShort ? new Thickness(24, 12, 24, 12) : new Thickness(24, 20, 24, 20);
        Resources["DashboardHeroActionsMargin"] = isShort ? new Thickness(0, 8, 0, 0) : new Thickness(0, 12, 0, 12);
    }

    private void UpdateDensity(bool isShort, bool compact)
    {
        Tag = isShort ? "Short" : null;
        Resources["DashboardRoomyOnly"] = isShort ? Visibility.Collapsed : Visibility.Visible;
        Resources["DashboardEmptyBenchmarkMargin"] = isShort ? new Thickness(0) : new Thickness(0, 24, 0, 24);
        UpdateHeroSpacing(isShort);
        Resources["DashboardHeroHeight"] = isShort ? 150d : compact ? 260d : 368d;
        Resources["DashboardFallbackHeight"] = Math.Min((double)Resources["DashboardHeroHeight"], 300d);
        Resources["DashboardHeroTitleSize"] = isShort ? 32d : compact ? 44d : 56d;
    }
}
