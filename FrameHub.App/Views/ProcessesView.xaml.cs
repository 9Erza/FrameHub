using FrameHub.App.ViewModels;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace FrameHub.App.Views;

public partial class ProcessesView : WpfUserControl
{
    private ProcessesViewModel? _viewModel;
    // Below the narrow width the inspector moves under the list; below the compact width it only slims down.
    private bool HasNarrowWorkspace => ActualWidth is > 0 and < 880;
    private bool HasCompactWorkspace => ActualWidth is > 0 and < 1100;

    public ProcessesView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => AttachViewModel();
        Loaded += (_, _) => AttachViewModel();
        Unloaded += (_, _) => DetachViewModel();
        SizeChanged += (_, _) => UpdateWorkspace();
        ProcessGrid.SizeChanged += (_, e) => UpdateProcessColumns(e.NewSize.Width);
        AttachViewModel();
    }

    private void AttachViewModel()
    {
        DetachViewModel();
        _viewModel = DataContext as ProcessesViewModel;
        if (_viewModel != null) _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        UpdateWorkspace();
    }

    private void DetachViewModel()
    {
        if (_viewModel != null) _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        _viewModel = null;
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ProcessesViewModel.SelectedProcess))
        {
            UpdateWorkspace();
            if (_viewModel?.SelectedProcess != null && HasNarrowWorkspace)
                Dispatcher.BeginInvoke(new Action(() => ProcessInspector.BringIntoView()), System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    private void UpdateProcessColumns(double width)
    {
        ProcessRuleColumn.Visibility = ColumnVisibility(width, 700);
        ProcessInstancesColumn.Visibility = ColumnVisibility(width, 660);
        ProcessPidColumn.Visibility = ColumnVisibility(width, 640);
    }

    private static System.Windows.Visibility ColumnVisibility(double width, double threshold) =>
        width >= threshold ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;

    private void UpdateWorkspace()
    {
        if (ProcessWorkspace == null || ProcessInspector == null) return;
        UpdateDensity();
        bool selected = _viewModel?.SelectedProcess != null;
        bool stacked = selected && HasNarrowWorkspace;
        bool sideBySide = selected && !stacked;
        ProcessWorkspace.Height = stacked ? Math.Max(680, ActualHeight - 120) : double.NaN;
        ProcessWorkspaceScroller.VerticalScrollBarVisibility = stacked ? System.Windows.Controls.ScrollBarVisibility.Auto : System.Windows.Controls.ScrollBarVisibility.Disabled;
        ProcessWorkspace.ColumnDefinitions[1].Width = new System.Windows.GridLength(sideBySide ? 14 : 0);
        ProcessWorkspace.ColumnDefinitions[2].Width = new System.Windows.GridLength(sideBySide ? HasCompactWorkspace ? 364 : 420 : 0);
        ProcessWorkspace.RowDefinitions[0].Height = new System.Windows.GridLength(stacked ? 1.3 : 1, System.Windows.GridUnitType.Star);
        ProcessWorkspace.RowDefinitions[1].Height = new System.Windows.GridLength(stacked ? 12 : 0);
        ProcessWorkspace.RowDefinitions[2].Height = new System.Windows.GridLength(stacked ? 1 : 0, System.Windows.GridUnitType.Star);
        System.Windows.Controls.Grid.SetColumn(ProcessInspector, stacked ? 0 : 2);
        System.Windows.Controls.Grid.SetRow(ProcessInspector, stacked ? 2 : 0);
    }

    /// <summary>Drops the secondary facts in a compact window; they stay available as tooltips.</summary>
    private void UpdateDensity()
    {
        var details = HasCompactWorkspace ? System.Windows.Visibility.Collapsed : System.Windows.Visibility.Visible;
        TopologyNote.Visibility = details;
        ProcessListHeader.Visibility = details;
        RunningState.Visibility = details;
        ExecutablePath.Visibility = details;
        RefreshButton.Tag = HasCompactWorkspace ? "Compact" : null;
    }
}
