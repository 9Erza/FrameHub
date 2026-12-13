using System.Windows;
using WpfGrid = System.Windows.Controls.Grid;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace FrameHub.App.Views;

public partial class HardwareView : WpfUserControl
{
    public HardwareView()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            UpdateOverview();
            UpdateSensorCards();
        };
    }

    /// <summary>Processor and graphics cards sit side by side while each keeps room for five core readings.</summary>
    private void UpdateSensorCards()
    {
        bool sideBySide = ActualWidth >= 900;
        ProcessorCards.ColumnDefinitions[1].Width = new GridLength(sideBySide ? 14 : 0);
        ProcessorCards.ColumnDefinitions[2].Width = sideBySide ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        WpfGrid.SetColumn(GpuCard, sideBySide ? 2 : 0);
        WpfGrid.SetRow(GpuCard, sideBySide ? 0 : 1);
        GpuCard.Margin = new Thickness(0, sideBySide ? 0 : 14, 0, 0);
    }

    private void UpdateOverview()
    {
        bool sideBySide = ActualWidth >= 900;
        HardwareOverview.ColumnDefinitions[0].Width = new GridLength(3, GridUnitType.Star);
        HardwareOverview.ColumnDefinitions[1].Width = new GridLength(sideBySide ? 14 : 0);
        HardwareOverview.ColumnDefinitions[2].Width = new GridLength(sideBySide ? 2 : 0, GridUnitType.Star);
        HardwareOverview.RowDefinitions[1].Height = new GridLength(sideBySide ? 0 : 14);
        WpfGrid.SetColumn(HardwareTimerPanel, sideBySide ? 2 : 0);
        WpfGrid.SetRow(HardwareTimerPanel, sideBySide ? 0 : 2);
    }
}
