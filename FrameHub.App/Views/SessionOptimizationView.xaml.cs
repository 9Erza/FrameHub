using System.Windows;
using System.Windows.Controls;

namespace FrameHub.App.Views;

public partial class SessionOptimizationView : System.Windows.Controls.UserControl
{
    private const double CompactWidth = 900;
    private const double WorkspaceMinimumHeight = 620;

    public SessionOptimizationView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateResponsiveLayout();
        SizeChanged += (_, _) => UpdateResponsiveLayout();
    }

    private void PageScrollViewer_Loaded(object sender, RoutedEventArgs e) => PageScrollViewer.ScrollToTop();

    /// <summary>
    /// Wide: the plan fills the page beside the setup column. Narrow: the setup comes first and the plan
    /// follows it. A short window scrolls instead of squeezing the tables away.
    /// </summary>
    private void UpdateResponsiveLayout()
    {
        if (PlanWorkspace == null || ActualWidth <= 0) return;
        if (ActualWidth < CompactWidth) StackPlanUnderSetup();
        else PlaceSetupBesidePlan(ActualWidth < 1080 ? 320 : 380);
    }

    private void StackPlanUnderSetup()
    {
        SetSetupColumn(gap: 0, width: 0, column: 0);
        SetPlanRow(row: 2, gap: 14, height: GridLength.Auto);
        PageRoot.Height = double.NaN;
    }

    private void PlaceSetupBesidePlan(double setupWidth)
    {
        SetSetupColumn(gap: 14, width: setupWidth, column: 2);
        SetPlanRow(row: 0, gap: 0, height: new GridLength(1, GridUnitType.Star));
        PageRoot.Height = Math.Max(ActualHeight, WorkspaceMinimumHeight);
    }

    private void SetSetupColumn(double gap, double width, int column)
    {
        PlanWorkspace.ColumnDefinitions[1].Width = new GridLength(gap);
        PlanWorkspace.ColumnDefinitions[2].Width = new GridLength(width);
        Grid.SetColumn(SessionConsolePanel, column);
    }

    private void SetPlanRow(int row, double gap, GridLength height)
    {
        PlanWorkspace.RowDefinitions[0].Height = height;
        PlanWorkspace.RowDefinitions[1].Height = new GridLength(gap);
        Grid.SetRow(SessionPlanPanel, row);
        Grid.SetRow(SessionSuspendedPanel, row);
    }
}
