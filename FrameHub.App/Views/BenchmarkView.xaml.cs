using WpfUserControl = System.Windows.Controls.UserControl;

namespace FrameHub.App.Views;

public partial class BenchmarkView : WpfUserControl
{
    public BenchmarkView()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateResponsiveLayout();
        SizeChanged += (_, _) => UpdateResponsiveLayout();
    }

    private void UpdateResponsiveLayout()
    {
        bool compact = ActualWidth > 0 && ActualWidth < 940;
        var listWidth = compact ? new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) : new System.Windows.GridLength(420);
        var columnGap = new System.Windows.GridLength(compact ? 0 : 14);
        var detailWidth = new System.Windows.GridLength(compact ? 0 : 1, System.Windows.GridUnitType.Star);

        UpdateCaptureLayout(compact, listWidth, columnGap, detailWidth);

        HistoryWorkspace.ColumnDefinitions[0].Width = listWidth;
        HistoryWorkspace.ColumnDefinitions[1].Width = columnGap;
        HistoryWorkspace.ColumnDefinitions[2].Width = detailWidth;
        HistoryWorkspace.RowDefinitions[0].Height = compact ? new System.Windows.GridLength(Math.Clamp(ActualHeight * 0.32, 150, 240)) : new System.Windows.GridLength(1, System.Windows.GridUnitType.Star);
        HistoryWorkspace.RowDefinitions[1].Height = new System.Windows.GridLength(compact ? 14 : 0);
        HistoryWorkspace.RowDefinitions[2].Height = compact ? new System.Windows.GridLength(1, System.Windows.GridUnitType.Star) : new System.Windows.GridLength(0);
        System.Windows.Controls.Grid.SetColumn(HistoryDetailPanel, compact ? 0 : 2);
        System.Windows.Controls.Grid.SetRow(HistoryDetailPanel, compact ? 2 : 0);

        UpdateComparisonLayout(compact);
    }

    private void UpdateCaptureLayout(bool compact, System.Windows.GridLength listWidth, System.Windows.GridLength columnGap, System.Windows.GridLength detailWidth)
    {
        CaptureWorkspace.ColumnDefinitions[0].Width = listWidth;
        CaptureWorkspace.ColumnDefinitions[1].Width = columnGap;
        CaptureWorkspace.ColumnDefinitions[2].Width = detailWidth;
        CaptureWorkspace.RowDefinitions[0].Height = compact ? System.Windows.GridLength.Auto : detailWidth;
        CaptureWorkspace.RowDefinitions[1].Height = columnGap;
        CaptureWorkspace.RowDefinitions[2].Height = compact ? System.Windows.GridLength.Auto : new System.Windows.GridLength(0);
        System.Windows.Controls.Grid.SetColumn(CaptureStatusPanel, compact ? 0 : 2);
        System.Windows.Controls.Grid.SetRow(CaptureStatusPanel, compact ? 2 : 0);
    }

    private void UpdateComparisonLayout(bool compact)
    {
        ComparisonWorkspace.ColumnDefinitions[1].Width = new System.Windows.GridLength(compact ? 0 : 14);
        ComparisonWorkspace.ColumnDefinitions[2].Width = new System.Windows.GridLength(compact ? 0 : 1, System.Windows.GridUnitType.Star);
        System.Windows.Controls.Grid.SetColumn(ComparisonDetailPanel, compact ? 0 : 2);
        System.Windows.Controls.Grid.SetRow(ComparisonDetailPanel, compact ? 1 : 0);
        ComparisonDetailPanel.Margin = new System.Windows.Thickness(0, compact ? 14 : 0, 0, 0);
    }
}
