using System.Windows;
using WpfGrid = System.Windows.Controls.Grid;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace FrameHub.App.Views;

public partial class HardwareView : WpfUserControl
{
    public HardwareView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => UpdateOverview();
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
