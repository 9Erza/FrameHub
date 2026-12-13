using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using System.Windows;
using WpfUserControl = System.Windows.Controls.UserControl;

namespace FrameHub.App.Views;

public partial class LibraryView : WpfUserControl
{
    private const double SideBySideWidth = 980;
    private LibraryViewModel? _viewModel;

    public LibraryView()
    {
        InitializeComponent();
        DataContextChanged += LibraryView_DataContextChanged;
        Loaded += (_, _) => { AttachViewModel(DataContext as LibraryViewModel); UpdateInspectorLayout(); UpdateEmptyLayout(); };
        Unloaded += (_, _) => AttachViewModel(null);
        SizeChanged += (_, _) => { UpdateInspectorLayout(); UpdateEmptyLayout(); UpdateTileSize(); };
    }

    private void LibraryView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        AttachViewModel(e.NewValue as LibraryViewModel);
    }

    private void AttachViewModel(LibraryViewModel? viewModel)
    {
        if (ReferenceEquals(_viewModel, viewModel))
        {
            return;
        }

        if (_viewModel != null)
        {
            _viewModel.InfoDialogRequested -= ViewModel_InfoDialogRequested;
            _viewModel.PropertyChanged -= ViewModel_PropertyChanged;
        }

        _viewModel = viewModel;

        if (_viewModel != null)
        {
            _viewModel.InfoDialogRequested += ViewModel_InfoDialogRequested;
            _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        }

        UpdateInspectorLayout();
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(LibraryViewModel.ShowSelectedDetail) or nameof(LibraryViewModel.ShowLibraryHome))
        {
            UpdateInspectorLayout();
        }
        if (e.PropertyName is nameof(LibraryViewModel.ShowManageLibrary) && _viewModel?.ShowManageLibrary == true)
        {
            FocusManageForm();
        }
        if (e.PropertyName is nameof(LibraryViewModel.HasLibraryItems))
        {
            UpdateEmptyLayout();
        }
    }

    /// <summary>
    /// The manual form replaces the catalog; keyboard focus moves to its first field once it is laid
    /// out. Opening is always user-initiated, so this is not focus theft.
    /// </summary>
    private void FocusManageForm() =>
        Dispatcher.BeginInvoke(new Action(() => ManualDisplayNameBox?.Focus()), System.Windows.Threading.DispatcherPriority.Loaded);

    /// <summary>
    /// Catalog and inspector sit side by side from 980 DIP of view width; below that the selected game
    /// takes the whole view, with a way back. Search, filter and selection are untouched by layout.
    /// </summary>
    private void UpdateInspectorLayout()
    {
        if (CatalogWorkspace == null) return;
        bool selected = _viewModel?.ShowSelectedDetail == true;
        bool wide = ActualWidth <= 0 || ActualWidth >= SideBySideWidth;
        bool sideBySide = selected && wide;
        bool detailOnly = selected && !wide;

        CatalogWorkspace.ColumnDefinitions[1].Width = new GridLength(sideBySide ? 16 : 0);
        CatalogWorkspace.ColumnDefinitions[2].Width = new GridLength(sideBySide ? InspectorWidth() : 0);
        System.Windows.Controls.Grid.SetColumn(LibraryInspectorPanel, detailOnly ? 0 : 2);
        LibraryCatalogPanel.Visibility = VisibleWhen(!detailOnly);
        LibraryTopRow.Visibility = VisibleWhen(!detailOnly);
        LibraryFilterRow.Visibility = VisibleWhen(!detailOnly);
        InspectorBackButton.Visibility = VisibleWhen(detailOnly);
        CatalogWorkspace.Margin = new Thickness(0, detailOnly ? 0 : 16, 0, 0);
        UpdateHeaderLabels(ActualWidth > 0 && ActualWidth < 900);
        UpdateTableColumns(sideBySide);
        ArrangeInspector(detailOnly);
    }

    /// <summary>Where each part of the inspector goes; the two arrangements differ only in these values.</summary>
    private sealed record InspectorArrangement
    {
        public required GridLength Controls { get; init; }
        public required GridLength Map { get; init; }
        public required int MapColumn { get; init; }
        public required int MapRow { get; init; }
        public required double ControlsGap { get; init; }
        public required int ModeColumns { get; init; }
        public required int PresetColumns { get; init; }
        public required int ActionsRow { get; init; }
        public required System.Windows.HorizontalAlignment ActionsAlignment { get; init; }
        public required Thickness ActionsMargin { get; init; }
        public required double ActionsWidth { get; init; }
        public required double HeaderGap { get; init; }
        public required Visibility Path { get; init; }
        public required double Padding { get; init; }
        public required string SurfaceKey { get; init; }
    }

    /// <summary>Next to the catalog everything stacks.</summary>
    private static readonly InspectorArrangement BesideCatalog = new()
    {
        Controls = new GridLength(1, GridUnitType.Star), Map = new GridLength(0), MapColumn = 0, MapRow = 1, ControlsGap = 0,
        ModeColumns = 2, PresetColumns = 4, ActionsRow = 1, ActionsAlignment = System.Windows.HorizontalAlignment.Stretch,
        ActionsMargin = new Thickness(0, 12, -8, 0), ActionsWidth = double.NaN, HeaderGap = 0, Path = Visibility.Visible,
        Padding = 16, SurfaceKey = "BrushSurface",
    };

    /// <summary>Alone on the page: controls beside the core map, actions on the title row.</summary>
    private static readonly InspectorArrangement OwnPage = new()
    {
        Controls = new GridLength(248), Map = new GridLength(1, GridUnitType.Star), MapColumn = 1, MapRow = 0, ControlsGap = 16,
        ModeColumns = 1, PresetColumns = 2, ActionsRow = 0, ActionsAlignment = System.Windows.HorizontalAlignment.Right,
        ActionsMargin = new Thickness(0), ActionsWidth = 336, HeaderGap = 348, Path = Visibility.Collapsed,
        Padding = 0, SurfaceKey = "InspectorBareSurface",
    };

    private void ArrangeInspector(bool alone)
    {
        InspectorArrangement layout = alone ? OwnPage : BesideCatalog;
        CpuEditor.ColumnDefinitions[0].Width = layout.Controls;
        CpuEditor.ColumnDefinitions[1].Width = layout.Map;
        System.Windows.Controls.Grid.SetColumn(CpuMap, layout.MapColumn);
        System.Windows.Controls.Grid.SetRow(CpuMap, layout.MapRow);
        CpuControls.Margin = new Thickness(0, 0, layout.ControlsGap, 0);
        CpuModeRow.Columns = layout.ModeColumns;
        CpuPresets.Columns = layout.PresetColumns;
        System.Windows.Controls.Grid.SetRow(InspectorActions, layout.ActionsRow);
        InspectorActions.HorizontalAlignment = layout.ActionsAlignment;
        InspectorActions.Margin = layout.ActionsMargin;
        InspectorActions.Width = layout.ActionsWidth;
        InspectorHeader.Margin = new Thickness(0, 0, layout.HeaderGap, 0);
        InspectorPath.Visibility = layout.Path;
        LibraryInspectorPanel.Padding = new Thickness(layout.Padding);
        LibraryInspectorPanel.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, layout.SurfaceKey);
    }

    /// <summary>A narrow table drops the source column before it cuts game names short.</summary>
    private void UpdateTableColumns(bool besideInspector)
    {
        double width = besideInspector ? ActualWidth - InspectorWidth() - 16 : ActualWidth;
        Resources["LibrarySourceColumn"] = new GridLength(width > 0 && width < 640 ? 0 : 76);
    }

    /// <summary>A short window gets smaller covers, so a whole row with its names stays in view.</summary>
    private void UpdateTileSize()
    {
        bool compact = ActualHeight > 0 && ActualHeight < 420;
        (double width, double height) = compact ? (146d, 150d) : (166d, 201d);
        Resources["LibraryCoverWidth"] = width;
        Resources["LibraryCoverHeight"] = height;
        Resources["LibrarySlotWidth"] = width + 12;
        // Name, note and the gap to the next row.
        Resources["LibrarySlotHeight"] = height + (compact ? 50d : 61d);
    }

    private double InspectorWidth() => ActualWidth <= 0 || ActualWidth >= 1100 ? 452 : 420;

    private void UpdateHeaderLabels(bool compact)
    {
        HeaderAddLabel.Visibility = VisibleWhen(!compact);
        HeaderScanLabel.Visibility = VisibleWhen(!compact);
        LibrarySearchBox.Width = compact ? 180 : 220;
    }

    private static Visibility VisibleWhen(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Empty-state zones sit side by side at >= 980 DIP of view width (welcome ~58%,
    /// sources panel ~42%) and stack vertically below it. The stacked layout uses
    /// three rows: welcome (Auto) + 16-DIP spacer + sources (Auto), so the sources
    /// panel always gets its own properly sized row and is never placed inside the
    /// spacer row (B1: previously two rows shared row 1 for spacer and panel,
    /// clipping the panel at narrow widths). Same elements, gaps 16.
    /// Filter/search state is untouched by layout; the zones only show while the
    /// library itself is empty (see the XAML visibility bindings).
    /// QA E F2: in the compact empty state the chrome above the cards is tightened
    /// (subtitle collapsed, smaller gaps, decorative glyph hidden) so the empty
    /// headline and the first CTA render inside the first viewport.
    /// </summary>
    private void UpdateEmptyLayout()
    {
        if (LibraryEmptyZones == null || LibraryWelcomePanel == null || LibrarySourcesPanel == null) return;
        bool sideBySide = ActualWidth <= 0 || ActualWidth >= 980;
        LibraryEmptyZones.ColumnDefinitions[0].Width = new GridLength(sideBySide ? 1.38 : 1, GridUnitType.Star);
        LibraryEmptyZones.ColumnDefinitions[1].Width = new GridLength(sideBySide ? 16 : 0);
        LibraryEmptyZones.ColumnDefinitions[2].Width = sideBySide
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(0);
        LibraryEmptyZones.RowDefinitions[1].Height = new GridLength(sideBySide ? 0 : 16);
        LibraryEmptyZones.RowDefinitions[2].Height = new GridLength(1, GridUnitType.Auto);
        System.Windows.Controls.Grid.SetColumn(LibraryWelcomePanel, 0);
        System.Windows.Controls.Grid.SetRow(LibraryWelcomePanel, 0);
        System.Windows.Controls.Grid.SetColumn(LibrarySourcesPanel, sideBySide ? 2 : 0);
        System.Windows.Controls.Grid.SetRow(LibrarySourcesPanel, sideBySide ? 0 : 2);

        bool compactEmpty = !sideBySide && _viewModel?.HasLibraryItems == false;
        WelcomeGlyph.Visibility = VisibleWhen(!compactEmpty);
        LibraryWelcomePanel.Padding = new Thickness(compactEmpty ? 12 : 20);
        WelcomeScanButton.Margin = new Thickness(0, compactEmpty ? 8 : 14, 0, 0);
        WelcomeSecondaryRow.Margin = new Thickness(0, compactEmpty ? 6 : 8, 0, 0);
    }

    private void LibraryItems_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, LibraryItems) || e.AddedItems.Count == 0 || _viewModel == null)
            return;

        var item = e.AddedItems[0];
        if (ReferenceEquals(item, _viewModel.SelectedItem)) return;
        if (_viewModel.SelectItemCommand.CanExecute(item)) _viewModel.SelectItemCommand.Execute(item);
    }

    private void ViewModel_InfoDialogRequested(string title, string message)
    {
        ModernDialogService.ShowInfo(Window.GetWindow(this), title, message);
    }

    private void ScanMenuButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button button && button.ContextMenu != null)
        {
            button.ContextMenu.PlacementTarget = button;
            button.ContextMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            button.ContextMenu.IsOpen = true;
            e.Handled = true;
        }
    }
}
