using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Services.Benchmarking;
using FrameHub.Core.Logging;
using FrameHub.App.ViewModels.GameOptimization;
using FrameHub.App.ViewModels.Library;
using FrameHub.Core.Models;
using FrameHub.Core.Models.GameOptimization;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services;
using FrameHub.Core.Services.GameOptimization;
using FrameHub.Core.Services.Library;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using WinFormsFolderDialog = System.Windows.Forms.FolderBrowserDialog;
using WinFormsOpenFileDialog = System.Windows.Forms.OpenFileDialog;

namespace FrameHub.App.ViewModels;

public sealed class LibraryViewModel : ViewModelBase, IDisposable
{
    public event Action<string, string>? InfoDialogRequested;
    public event Action<LibraryItem>? BenchmarkRequested;

    private readonly LocalizationService _localization;
    private readonly AppRuntimeService _runtime;
    private readonly LibraryService _libraryService;
    private readonly ProcessScannerService _processScanner;
    private readonly IAppLibraryLaunchService _launchService;
    private readonly SteamLibraryScanner _steamScanner = new();
    private readonly EpicLibraryScanner _epicScanner = new();
    private readonly RiotLibraryScanner _riotScanner = new();
    private readonly GogLibraryScanner _gogScanner = new();
    private readonly UbisoftLibraryScanner _ubisoftScanner = new();
    private readonly CustomFolderScanner _customScanner = new();
    private readonly Cs2OptimizationService _cs2Service;
    private string _newDisplayName = string.Empty;
    private string _newExecutablePath = string.Empty;
    private LibraryItemType _newItemType = LibraryItemType.Game;
    private string _statusMessage = string.Empty;
    private bool _isBusy;
    private LibraryItemViewModel? _selectedItem;
    private ProcessProfile? _selectedOptimizationProfile;
    private string _selectedPriority = string.Empty;
    private OptimizationModeOptionViewModel? _selectedOptimizationModeOption;
    private bool _disposed;
    private int _runtimeRefreshSequence;
    private CancellationTokenSource? _postLaunchRefreshCts;

    /// <summary>One-shot delay before the post-launch runtime-status refresh. Test seam.</summary>
    internal Func<TimeSpan, CancellationToken, Task>? PostLaunchRefreshDelayProvider { get; set; }

    private static readonly TimeSpan PostLaunchRefreshDelay = TimeSpan.FromSeconds(2);
    public string Title => _localization.T("Library.Title");
    public string Subtitle => _localization.T("Library.Subtitle");
    public string ScanTitle => _localization.T("Library.ScanTitle");
    public string ManualTitle => _localization.T("Library.ManualTitle");
    public string ManageLibraryTitle => _localization.T("Library.ManageTitle");
    public string ItemsTitle => _localization.T("Library.ItemsTitle");
    public string CustomFoldersTitle => _localization.T("Library.CustomFoldersTitle");
    public string EmptyText => _localization.T("Library.Empty");
    /// <summary>Empty-library headline: a single unambiguous initial state, never "ready".</summary>
    public string EmptyTitle => _localization.T("Library.EmptyTitle");
    public string IndividualSourcesText => _localization.T("Library.IndividualSources");
    public string DisplayNameLabel => _localization.T("Library.DisplayName");
    public string ExecutableLabel => _localization.T("Library.Executable");
    public string TypeLabel => IsPolish ? "Rodzaj dodawanej pozycji" : "Item type";
    public string GameTypeText => _localization.T("Library.Type.Game");
    public string AppTypeText => _localization.T("Library.Type.App");
    public string BackgroundAppTypeText => _localization.T("Library.Type.BackgroundApp");
    public string LauncherTypeText => _localization.T("Library.Type.Launcher");
    public string BrowseText => _localization.T("Library.Browse");
    public string AddManualText => _localization.T("Library.AddManual");
    public string ScanSteamText => _localization.T("Library.ScanSteam");
    public string ScanEpicText => _localization.T("Library.ScanEpic");
    public string ScanRiotText => _localization.T("Library.ScanRiot");
    public string ScanAllText => _localization.T("Library.ScanAll");
    public string AddFolderText => _localization.T("Library.AddFolder");
    public string ScanCustomText => _localization.T("Library.ScanCustom");
    public string RefreshStatusText => _localization.T("Library.RefreshStatus");
    public string SafetyNoteDescription => _localization.T("Library.SafetyDescription");
    public string RemoveText => _localization.T("Library.Remove");
    public string ReadyCountText => string.Format(_localization.T("Library.ReadyCount"), Items.Count(x => x.IsReady), Items.Count);
    public string DetailsTitle => _localization.T("Library.DetailsTitle");
    public string NoSelectionText => _localization.T("Library.NoSelection");
    private bool IsSelectedItemRiot => SelectedItem?.Item.Source == LibrarySource.Riot;

    public string LaunchText => IsSelectedItemRiot
        ? _localization.T("Library.LaunchRiot")
        : _localization.T("Library.Launch");

    /// <summary>Neutral eligibility explanation shown when benchmark capture is disabled for the selected item.</summary>
    public string? BenchmarkButtonTooltip =>
        SelectedItem?.Item is { Type: LibraryItemType.Game, AllowBenchmark: false }
            ? _localization.T("Library.BenchmarkUnavailable")
            : null;

    /// <summary>Explains that FrameHub never modifies protected Riot game processes (profile management stays available).</summary>
    public string? ApplyProfileButtonTooltip => IsSelectedItemRiot
        ? _localization.T("Library.RiotOptimizeNote")
        : null;
    public string RemoteControlOptInText => _localization.T("Library.RemoteControlOptIn");
    public string RemoteControlOptInHint => _localization.T("Library.RemoteControlOptInHint");
    public string OpenFolderText => _localization.T("Library.OpenFolder");
    public string BenchmarkText => _localization.T("Library.Benchmark");
    public string ProfileEditorTitle => _localization.T("Library.ProfileEditorTitle");
    public string ProfileEditorHintText => _localization.T("Library.ProfileEditorHint");
    public string CpuCoresTitle => _localization.T("Library.CpuCores");
    public string CpuThreadsTitle => _localization.T("Library.CpuThreads");
    public string CreateUpdateProfileText => HasSelectedOptimizationProfile
        ? _localization.T("Library.UpdateOptimizationProfile")
        : _localization.T("Library.CreateOptimizationProfile");
    public string ApplyProfileText => _localization.T("Library.ApplyProfileNow");
    public string CpuTabTitle => IsPolish ? "Optymalizacja procesora" : "CPU optimization";
    public string SelectAllText => _localization.T("Processes.SelectAll");
    public string ClearAllText => _localization.T("Processes.ClearAll");
    public string DisableSmtText => _localization.T("Processes.DisableSmt");
    public string DisableECoresText => _localization.T("Processes.DisableECores");
    public string PriorityLabel => _localization.T("Processes.Priority");
    public string ModeLabel => _localization.T("Processes.Mode");
    public string CpuInfoTitle => _localization.T("Library.CpuInfo.Title");
    public string DetectedProcessorLabel => _localization.T("Library.CpuInfo.DetectedProcessor");
    public string DetectedProcessorText => BuildDetectedProcessorText();
    public string RecommendedPresetTitle => _localization.T("Library.CpuInfo.RecommendedPresetTitle");
    public string RecommendedPresetText => BuildRecommendedPresetText();
    public string CpuModeExplanationTitle => _localization.T("Library.CpuInfo.ModeExplanationTitle");
    public string CpuSetsExplanation => _localization.T("Library.CpuInfo.CpuSetsExplanation");
    public string AffinityExplanation => _localization.T("Library.CpuInfo.AffinityExplanation");
    public string TestWarningText => _localization.T("Library.CpuInfo.TestWarning");
    public string CpuTipsTitle => _localization.T("Library.CpuInfo.TipsTitle");
    public string CoreZeroTitle => _localization.T("Library.CpuInfo.CoreZeroTitle");
    public string CoreZeroExplanation => _localization.T("Library.CpuInfo.CoreZeroExplanation");
    public string SmtTitle => _localization.T("Library.CpuInfo.SmtTitle");
    public string SmtExplanation => _localization.T("Library.CpuInfo.SmtExplanation");
    public string IntelECoreTitle => _localization.T("Library.CpuInfo.IntelECoreTitle");
    public string IntelECoreExplanation => _localization.T("Library.CpuInfo.IntelECoreExplanation");
    public string CurrentOptimizationProfileTitle => HasSelectedOptimizationProfile
        ? _localization.T("Library.CurrentProfile.Title")
        : _localization.T("Library.NoProfile.Title");
    public string CurrentOptimizationProfileText => BuildCurrentOptimizationProfileText();
    public bool HasSelectedOptimizationProfile => SelectedOptimizationProfile != null;


    private bool IsPolish => _localization.CurrentLanguage == "pl";

    public ObservableCollection<LibraryItemViewModel> Items { get; } = new();
    public ObservableCollection<string> CustomFolders { get; } = new();

    private string _searchText = string.Empty;
    private int _selectedFilterIndex;
    private bool _showManageLibrary;
    private IReadOnlyDictionary<string, LibraryLastCapture> _newestCaptures = new Dictionary<string, LibraryLastCapture>();

    /// <summary>Where the table reads capture results from; replaced by tests.</summary>
    internal BenchmarkStorageService CaptureStorage { get; init; } = new();

    /// <summary>
    /// List filter: 0 all, 1 ready, 2 running, 3 CS2, 4 missing executable.
    /// </summary>
    public int SelectedFilterIndex
    {
        get => _selectedFilterIndex;
        set
        {
            if (SetProperty(ref _selectedFilterIndex, value))
            {
                RefreshFilteredItems();
            }
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty))
            {
                RefreshFilteredItems();
            }
        }
    }

    /// <summary>The filter chips, in the order of <see cref="SelectedFilterIndex"/>.</summary>
    public ObservableCollection<LibraryFilterChip> FilterLabels { get; } = new();
    public ObservableCollection<LibraryItemViewModel> FilteredItems { get; } = new();
    public bool HasFilteredItems => FilteredItems.Count > 0;
    public bool HasNoFilteredItems => FilteredItems.Count == 0;

    /// <summary>
    /// True when the library itself holds at least one entry, regardless of the active
    /// search/filter. The "empty library" panel keys off this; the "no matches" panel
    /// keys off <see cref="HasNoFilteredItems"/> instead (QA B-R1: binding both panels
    /// to ListBox.HasItems made the filtered state unreachable).
    /// </summary>
    public bool HasLibraryItems => Items.Count > 0;

    public bool ShowManageLibrary
    {
        get => _showManageLibrary;
        set => SetProperty(ref _showManageLibrary, value);
    }

    public string SearchPlaceholder => _localization.T("Library.SearchPlaceholder");
    public string FilterLabel => _localization.T("Library.FilterLabel");
    public string AddManuallyText => _localization.T("Library.AddManually");
    public string ScanMenuText => _localization.T("Library.ScanMenu");
    public string EmptyFilteredText => _localization.T("Library.EmptyFiltered");
    public string ClearFilterText => _localization.T("Library.ClearFilter");
    public ICommand ClearLibraryFilterCommand { get; }
    public ICommand CloseManageLibraryCommand { get; }
    public string CloseText => _localization.T("Library.CloseForm");
    public string SourcesNoteText => _localization.T("Library.SourcesNote");
    /// <summary>FH-100-007: visible hint that selecting a row opens CPU configuration; selection never launches.</summary>
    public string SelectHintText => _localization.T("Library.SelectHint");
    /// <summary>FH-100-007: discreet per-row affordance opening the same selection (no launch).</summary>
    public string ConfigureActionText => _localization.T("Library.ConfigureAction");
    /// <summary>FH-100-007: inspector headline naming the game being configured.</summary>
    public string InspectorTitle => string.Format(_localization.T("Library.InspectorTitle"), SelectedItem?.DisplayName ?? NoSelectionText);

    public void RefreshFilteredItems()
    {
        var filtered = Items.Where(MatchesFilter).ToList();
        // Rebuilding an unchanged list would throw the scroll position away on every status refresh.
        if (!filtered.SequenceEqual(FilteredItems))
        {
            FilteredItems.Clear();
            foreach (var item in filtered)
            {
                FilteredItems.Add(item);
            }

            // Clearing the list clears its selection, so the selected game is announced again.
            OnPropertyChanged(nameof(SelectedItem));
        }

        for (int filter = 0; filter < FilterLabels.Count; filter++)
        {
            FilterLabels[filter].Count = Items.Count(item => Matches(filter, item));
        }

        OnPropertyChanged(nameof(HasFilteredItems));
        OnPropertyChanged(nameof(HasNoFilteredItems));
        OnPropertyChanged(nameof(HasLibraryItems));
    }

    /// <summary>
    /// Clears the catalog search/filter back to the unfiltered state (empty-state UX).
    /// Local view state only; no library mutation and no new domain owner.
    /// </summary>
    public void ClearLibraryFilter()
    {
        SearchText = string.Empty;
        SelectedFilterIndex = 0;
    }

    private bool MatchesFilter(LibraryItemViewModel item)
    {
        return Matches(_selectedFilterIndex, item) && MatchesSearchText(item);
    }

    private bool Matches(int filter, LibraryItemViewModel item) =>
        filter switch
        {
            1 => item.IsReady,
            2 => item.IsRunning,
            3 => _cs2Service.IsCs2LibraryItem(item.Item),
            4 => item.IsExecutableMissing,
            _ => true
        };

    private bool MatchesSearchText(LibraryItemViewModel item)
    {
        if (string.IsNullOrWhiteSpace(_searchText)) return true;
        string query = _searchText.Trim();
        return item.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || item.ProcessName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || item.ExecutablePath.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Renames the chips in place, so the selected one stays selected.</summary>
    private void RebuildFilterLabels()
    {
        string[] keys = ["Library.Filter.All", "Library.Filter.Ready", "Library.Filter.Running", "Library.Filter.Cs2", "Library.Filter.MissingExe"];
        for (int filter = 0; filter < keys.Length; filter++)
        {
            if (filter == FilterLabels.Count) FilterLabels.Add(new LibraryFilterChip());
            FilterLabels[filter].Label = _localization.T(keys[filter]);
        }
    }

    public ObservableCollection<CoreInfo> Cores { get; } = new();
    public IEnumerable<CoreInfo> PhysicalCores => Cores.Where(core => !core.IsThread);
    public IEnumerable<CoreInfo> ThreadCores => Cores.Where(core => core.IsThread);
    public ObservableCollection<string> AvailablePriorities { get; } = new();
    public ObservableCollection<OptimizationModeOptionViewModel> AvailableOptimizationModes { get; } = new();

    public ICommand ScanSteamCommand { get; }
    public ICommand ScanEpicCommand { get; }
    public ICommand ScanRiotCommand { get; }
    public ICommand ScanAllCommand { get; }
    public ICommand BrowseExecutableCommand { get; }
    public ICommand AddManualCommand { get; }
    public ICommand AddFolderCommand { get; }
    public ICommand ScanCustomCommand { get; }
    public ICommand RefreshStatusCommand { get; }
    public ICommand OpenManageLibraryCommand { get; }
    public ICommand RemoveItemCommand { get; }
    public ICommand SelectItemCommand { get; }
    public ICommand LaunchSelectedCommand { get; }
    public ICommand OpenSelectedFolderCommand { get; }
    public ICommand BenchmarkSelectedCommand { get; }
    public ICommand CreateUpdateProfileCommand { get; }
    public ICommand ApplyLinkedProfileCommand { get; }
    public ICommand SelectAllCoresCommand { get; }
    public ICommand ClearAllCoresCommand { get; }
    public ICommand DisableSmtCommand { get; }
    public ICommand DisableECoresCommand { get; }

    public string NewDisplayName
    {
        get => _newDisplayName;
        set => SetProperty(ref _newDisplayName, value);
    }

    public string NewExecutablePath
    {
        get => _newExecutablePath;
        set
        {
            if (!SetProperty(ref _newExecutablePath, value)) return;
            if (File.Exists(value) && string.IsNullOrWhiteSpace(NewDisplayName))
            {
                NewDisplayName = Path.GetFileNameWithoutExtension(value);
            }
        }
    }

    public LibraryItemType NewItemType
    {
        get => _newItemType;
        set => SetProperty(ref _newItemType, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set
        {
            if (SetProperty(ref _statusMessage, value))
            {
                OnPropertyChanged(nameof(HasStatusMessage));
            }
        }
    }

    /// <summary>True while an action or state message is worth showing next to the count.</summary>
    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(_statusMessage);

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            // Scans finish asynchronously; re-enable the scan commands without waiting for input.
            if (SetProperty(ref _isBusy, value)) System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public LibraryItemViewModel? SelectedItem
    {
        get => _selectedItem;
        set
        {
            if (!SetProperty(ref _selectedItem, value)) return;
            LoadProfileForSelectedItem();
            Cs2Optimization.SelectedLibraryItem = value;
            OnPropertyChanged(nameof(CurrentOptimizationProfileText));
            OnPropertyChanged(nameof(IsCs2Selected));
            OnPropertyChanged(nameof(InspectorTitle));
            OnPropertyChanged(nameof(ShowLibraryHome));
            OnPropertyChanged(nameof(ShowSelectedDetail));
            OnPropertyChanged(nameof(LaunchText));
            OnPropertyChanged(nameof(BenchmarkButtonTooltip));
            OnPropertyChanged(nameof(ApplyProfileButtonTooltip));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public ProcessProfile? SelectedOptimizationProfile
    {
        get => _selectedOptimizationProfile;
        private set
        {
            if (!SetProperty(ref _selectedOptimizationProfile, value)) return;
            OnPropertyChanged(nameof(HasSelectedOptimizationProfile));
            OnPropertyChanged(nameof(CurrentOptimizationProfileTitle));
            OnPropertyChanged(nameof(CurrentOptimizationProfileText));
            OnPropertyChanged(nameof(CreateUpdateProfileText));
        }
    }

    public bool ShowLibraryHome => SelectedItem == null;
    public bool ShowSelectedDetail => SelectedItem != null;
    public Cs2OptimizationViewModel Cs2Optimization { get; }
    public bool IsCs2Selected => Cs2Optimization.IsCs2Selected;

    public string SelectedPriority
    {
        get => _selectedPriority;
        set => SetProperty(ref _selectedPriority, value);
    }

    public OptimizationMode? SelectedOptimizationMode
    {
        get => _selectedOptimizationModeOption?.Mode;
        set
        {
            var normalized = value.HasValue && (int)value.Value == 2 ? OptimizationMode.Affinity : value;
            SelectedOptimizationModeOption = normalized.HasValue
                ? AvailableOptimizationModes.FirstOrDefault(x => x.Mode == normalized.Value)
                : null;
        }
    }

    public OptimizationModeOptionViewModel? SelectedOptimizationModeOption
    {
        get => _selectedOptimizationModeOption;
        set => SetProperty(ref _selectedOptimizationModeOption, value);
    }

    /// <summary>Table instead of cover grid; remembered between runs.</summary>
    public bool IsTableView
    {
        get => _runtime.Settings.LibraryTableView;
        set
        {
            if (_runtime.Settings.LibraryTableView == value) return;
            _runtime.Settings.LibraryTableView = value;
            _runtime.SaveSettings(_runtime.Settings);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsGridView));
            LoadCaptureHistoryForTable();
        }
    }

    public bool IsGridView => !IsTableView;
    public ICommand ShowGridCommand { get; }
    public ICommand ShowTableCommand { get; }
    public string GridViewText => _localization.T("Library.View.Grid");
    public string TableViewText => _localization.T("Library.View.Table");
    public string NameColumnTitle => _localization.T("Library.Column.Name");
    public string SourceColumnTitle => _localization.T("Library.Column.Source");
    public string ProfileColumnTitle => _localization.T("Library.Column.Profile");
    public string StatusColumnTitle => _localization.T("Library.Column.Status");
    public string FpsColumnTitle => _localization.T("Library.Column.Fps");
    public string LastCaptureColumnTitle => _localization.T("Library.Column.LastCapture");

    /// <summary>Completion of the latest history read, for callers that need the columns filled.</summary>
    internal Task CaptureHistoryTask { get; private set; } = Task.CompletedTask;

    /// <summary>Only the table shows capture results, so the grid never reads them.</summary>
    private void LoadCaptureHistoryForTable()
    {
        if (IsTableView) CaptureHistoryTask = LoadCaptureHistoryAsync();
    }

    private async Task LoadCaptureHistoryAsync()
    {
        try
        {
            _newestCaptures = await Task.Run(() => LibraryLastCapture.NewestPerGame(CaptureStorage.EnumerateSessions().Sessions));
            foreach (var item in Items.ToList()) item.SetLastCapture(_newestCaptures.GetValueOrDefault(item.Id));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LoggerService.Instance.Warn($"Benchmark history could not be read for the library: {ex.Message}");
        }
    }

    public LibraryViewModel(LocalizationService localization, AppRuntimeService runtime, LibraryService? libraryService = null, ProcessScannerService? processScanner = null, IAppLibraryLaunchService? launchService = null)
    {
        _localization = localization;
        _runtime = runtime;
        _cs2Service = new Cs2OptimizationService(arbiter: runtime.BenchmarkCoordinator);
        Cs2Optimization = new Cs2OptimizationViewModel(_localization, _runtime, _cs2Service, () => SelectedItem = null);
        _libraryService = libraryService ?? new LibraryService();
        _processScanner = processScanner ?? runtime.ProcessScanner;
        _launchService = launchService ?? runtime.LaunchService;

        foreach (var core in _runtime.Cores) Cores.Add(core);
        OnPropertyChanged(nameof(PhysicalCores));
        OnPropertyChanged(nameof(ThreadCores));
        RefreshOptimizationModes();
        RefreshPriorities();
        ApplyUnoptimizedCpuEditorSelection();

        ScanSteamCommand = new RelayCommand(_ => ScanSteam(), _ => !IsBusy);
        ScanEpicCommand = new RelayCommand(_ => ScanEpic(), _ => !IsBusy);
        ScanRiotCommand = new RelayCommand(_ => ScanRiot(), _ => !IsBusy);
        ScanAllCommand = new RelayCommand(_ => ScanAll(), _ => !IsBusy);
        BrowseExecutableCommand = new RelayCommand(_ => BrowseExecutable());
        AddManualCommand = new RelayCommand(_ => AddManual(), _ => File.Exists(NewExecutablePath));
        AddFolderCommand = new RelayCommand(_ => AddCustomFolder());
        ScanCustomCommand = new RelayCommand(_ => ScanCustom(), _ => !IsBusy);
        RefreshStatusCommand = new RelayCommand(_ => RefreshRuntimeState());
        // FH-100-003: the manual form is secondary. Opening it must never
        // accidentally close it again, so both entry buttons only open.
        OpenManageLibraryCommand = new RelayCommand(_ => ShowManageLibrary = true);
        ClearLibraryFilterCommand = new RelayCommand(_ => ClearLibraryFilter());
        CloseManageLibraryCommand = new RelayCommand(_ => ShowManageLibrary = false);
        ShowGridCommand = new RelayCommand(_ => IsTableView = false);
        ShowTableCommand = new RelayCommand(_ => IsTableView = true);
        RemoveItemCommand = new RelayCommand(parameter => RemoveItem(parameter as LibraryItemViewModel));
        SelectItemCommand = new RelayCommand(parameter => SelectedItem = parameter as LibraryItemViewModel);
        LaunchSelectedCommand = new RelayCommand(_ => LaunchSelected(), _ => SelectedItem != null && IsSelectedItemLaunchable());
        OpenSelectedFolderCommand = new RelayCommand(_ => OpenSelectedFolder(), _ => SelectedItem != null);
        BenchmarkSelectedCommand = new RelayCommand(_ => RequestBenchmark(), _ => SelectedItem != null && SelectedItem.Item.Type == LibraryItemType.Game && SelectedItem.Item.AllowBenchmark);
        CreateUpdateProfileCommand = new RelayCommand(_ => CreateOrUpdateProfileForSelected(), _ => SelectedItem != null && !string.IsNullOrWhiteSpace(SelectedItem.Item.ProcessName));
        ApplyLinkedProfileCommand = new RelayCommand(_ => ApplyLinkedProfile(), _ => SelectedItem != null && !string.IsNullOrWhiteSpace(SelectedItem.Item.ProcessName));
        SelectAllCoresCommand = new RelayCommand(_ => SetAllCores(true));
        ClearAllCoresCommand = new RelayCommand(_ => SetAllCores(false));
        DisableSmtCommand = new RelayCommand(_ => DisableSmtThreads());
        DisableECoresCommand = new RelayCommand(_ => DisableEfficiencyCores());


        Items.CollectionChanged += OnLibraryItemsChanged;
        RebuildFilterLabels();
        Reload();
        RefreshFilteredItems();
    }

    private void OnLibraryItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        RefreshFilteredItems();
    }

    public void RefreshTexts()
    {
        Cs2Optimization.RefreshTexts();
        foreach (var item in Items) item.RefreshTexts();
        foreach (var mode in AvailableOptimizationModes) mode.RefreshTexts();
        RefreshOptimizationModes();
        RefreshPriorities();
        RebuildFilterLabels();
        RefreshFilteredItems();
        OnPropertyChanged(string.Empty);
    }

    public void Reload()
    {
        Items.Clear();
        foreach (var item in _libraryService.LoadItems()) Items.Add(CreateItemViewModel(item));
        // A rescan rebuilds the rows; they keep the results already read.
        foreach (var item in Items) item.SetLastCapture(_newestCaptures.GetValueOrDefault(item.Id));

        CustomFolders.Clear();
        foreach (string folder in _runtime.Settings.CustomLibraryLocations) CustomFolders.Add(folder);

        RefreshRuntimeState();
        // FH-100-003: entering a populated library keeps the secondary manual
        // form collapsed; catalog and scan stay primary. The empty state owns
        // its own onboarding actions, so the expander stays shut there too
        // until the user opens it explicitly.
        ShowManageLibrary = false;
        // An empty library must never claim readiness: keep the state message
        // silent until the first item (or action feedback) gives it meaning.
        // The ready count above the catalog already states readiness; a second "Library ready."
        // line repeated it. The status line is reserved for action feedback and warnings.
        StatusMessage = string.Empty;
        OnPropertyChanged(nameof(ReadyCountText));
    }

    private void BrowseExecutable()
    {
        using var dialog = new WinFormsOpenFileDialog
        {
            Filter = IsPolish ? "Pliki wykonywalne (*.exe)|*.exe|Wszystkie pliki (*.*)|*.*" : "Executable files (*.exe)|*.exe|All files (*.*)|*.*",
            Title = IsPolish ? "Wybierz plik wykonywalny" : "Select executable"
        };

        if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            NewExecutablePath = dialog.FileName;
            if (string.IsNullOrWhiteSpace(NewDisplayName)) NewDisplayName = Path.GetFileNameWithoutExtension(dialog.FileName);
        }
    }

    private void AddManual()
    {
        if (!File.Exists(NewExecutablePath))
        {
            StatusMessage = _localization.T("Library.ExecutableMissing");
            return;
        }

        var item = ExecutableResolver.CreateManualItemFromExecutable(NewExecutablePath, NewItemType);
        if (!string.IsNullOrWhiteSpace(NewDisplayName)) item.DisplayName = NewDisplayName.Trim();
        MergeAndSave(new[] { item }, _localization.T("Library.ManualAdded"));
        SelectedItem = Items.FirstOrDefault(x => x.Item.ExecutablePath?.Equals(item.ExecutablePath, StringComparison.OrdinalIgnoreCase) == true);

        NewDisplayName = string.Empty;
        NewExecutablePath = string.Empty;
        NewItemType = LibraryItemType.Game;
    }

    private void ScanSteam() => ScanWith(() => _steamScanner.Scan(), "Steam");
    private void ScanEpic() => ScanWith(() => _epicScanner.Scan(), "Epic");
    private void ScanRiot() => ScanWith(() => _riotScanner.Scan(), "Riot");

    /// <summary>
    /// Scanning walks every install folder (up to five levels) to pick the game executable,
    /// which took seconds on large libraries and froze the window. The file-system work now
    /// runs on the thread pool; merging, saving and the collection update stay on the UI thread.
    /// </summary>
    private async void ScanAll()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusMessage = _localization.T("Library.Scanning");
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        try
        {
            var (items, warnings) = await Task.Run(() =>
            {
                var found = new List<LibraryItem>();
                var notes = new List<string>();
                foreach (var result in new[] { _steamScanner.Scan(), _epicScanner.Scan(), _riotScanner.Scan(), _gogScanner.Scan(), _ubisoftScanner.Scan() })
                {
                    found.AddRange(result.Items);
                    notes.AddRange(result.Warnings);
                }

                return (found, notes);
            });
            await OnUiThreadAsync(dispatcher, () =>
            {
                MergeAndSave(items, string.Format(_localization.T("Library.ScanResult"), items.Count));
                AppendWarnings(warnings);
            });
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Warn($"Library scan failed: {ex.Message}");
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void AddCustomFolder()
    {
        using var dialog = new WinFormsFolderDialog
        {
            Description = IsPolish ? "Wybierz folder z grami albo aplikacjami przenośnymi" : "Select folder with games or portable apps",
            UseDescriptionForTitle = true
        };

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        string folder = dialog.SelectedPath;
        if (_runtime.Settings.CustomLibraryLocations.Any(x => x.Equals(folder, StringComparison.OrdinalIgnoreCase))) return;

        _runtime.Settings.CustomLibraryLocations.Add(folder);
        _runtime.SaveSettings(_runtime.Settings);
        CustomFolders.Add(folder);
        StatusMessage = string.Format(_localization.T("Library.FolderAdded"), folder);
    }

    private void ScanCustom() => ScanWith(() => _customScanner.Scan(_runtime.Settings.CustomLibraryLocations), "Custom");

    private async void ScanWith(Func<FrameHub.Core.Models.Library.LibraryScanResult> scan, string sourceName)
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusMessage = _localization.T("Library.Scanning");
        var dispatcher = System.Windows.Threading.Dispatcher.CurrentDispatcher;
        try
        {
            var result = await Task.Run(scan);
            await OnUiThreadAsync(dispatcher, () =>
            {
                MergeAndSave(result.Items, string.Format(_localization.T("Library.SourceScanResult"), sourceName, result.Items.Count));
                AppendWarnings(result.Warnings);
            });
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Warn($"Library {sourceName} scan failed: {ex.Message}");
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Collections bound to the view may only change on the dispatcher thread. The await normally
    /// resumes there already; when it does not (no synchronization context), marshal explicitly.
    /// </summary>
    private static Task OnUiThreadAsync(System.Windows.Threading.Dispatcher dispatcher, Action action)
    {
        if (dispatcher.CheckAccess())
        {
            action();
            return Task.CompletedTask;
        }

        return dispatcher.InvokeAsync(action).Task;
    }

    private void MergeAndSave(IEnumerable<LibraryItem> newItems, string message)
    {
        var merged = _libraryService.MergeItems(Items.Select(x => x.Item), newItems);
        _libraryService.SaveItems(merged);
        Items.Clear();
        foreach (var item in merged) Items.Add(CreateItemViewModel(item));

        RefreshRuntimeState();
        StatusMessage = message;
        _runtime.AddActivity(message);
        OnPropertyChanged(nameof(ReadyCountText));
    }

    private void RemoveItem(LibraryItemViewModel? item)
    {
        if (item == null) return;
        if (SelectedItem == item) SelectedItem = null;
        Items.Remove(item);
        _libraryService.SaveItems(Items.Select(x => x.Item));
        StatusMessage = string.Format(_localization.T("Library.ItemRemoved"), item.DisplayName);
        OnPropertyChanged(nameof(ReadyCountText));
    }

    /// <summary>
    /// Bounded runtime-status refresh for Library view activation: one fresh running-state
    /// check only. No game-source rescan, no persistence change, no timer.
    /// FH-100-003: entering a populated library keeps the secondary manual form
    /// collapsed so catalog and scan stay primary.
    /// </summary>
    public void Activate()
    {
        if (HasLibraryItems)
        {
            ShowManageLibrary = false;
        }

        LoadCaptureHistoryForTable();
        RefreshRuntimeState();
    }

    /// <summary>
    /// Completion of the most recent runtime-state refresh. The refresh is fire-and-forget for
    /// the UI; tests without a dispatcher await it so its continuation (which runs on the
    /// thread pool when no synchronization context exists) cannot race their own assertions.
    /// </summary>
    internal Task RuntimeRefreshTask { get; private set; } = Task.CompletedTask;

    private void RefreshRuntimeState() => RuntimeRefreshTask = RefreshRuntimeStateAsync();

    private async Task RefreshRuntimeStateAsync()
    {
        int sequence = ++_runtimeRefreshSequence;
        // Materialize on the UI thread before the first await: the scanner
        // enumerates on a thread-pool thread after ConfigureAwait(false), so a
        // deferred Items.Select(...) would race with Clear/Add from scans.
        List<LibraryItem> itemsSnapshot = Items.Select(item => item.Item).ToList();
        try
        {
            IReadOnlySet<string> runningIds = await _processScanner
                .FindRunningLibraryItemIdsAsync(itemsSnapshot);

            // A newer refresh (manual, activation or post-launch pulse) superseded this one.
            if (sequence != _runtimeRefreshSequence) return;

            foreach (var item in Items)
            {
                item.UpdateRuntimeState(runningIds.Contains(item.Id));
            }

            OnPropertyChanged(nameof(ReadyCountText));
            RefreshFilteredItems();
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Debug($"Library runtime-state refresh failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Schedules exactly one delayed runtime-state refresh after a successful launch. This is a
    /// single bounded pulse (never a polling loop): if the game process has not appeared yet the
    /// row legitimately stays "Not running" until the next activation or manual refresh.
    /// </summary>
    private void SchedulePostLaunchRuntimeRefresh()
    {
        _postLaunchRefreshCts?.Cancel();
        _postLaunchRefreshCts?.Dispose();
        var cts = new CancellationTokenSource();
        _postLaunchRefreshCts = cts;
        _ = RunPostLaunchRuntimeRefreshAsync(cts.Token);
    }

    private async Task RunPostLaunchRuntimeRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            Func<TimeSpan, CancellationToken, Task> delay = PostLaunchRefreshDelayProvider ?? Task.Delay;
            await delay(PostLaunchRefreshDelay, cancellationToken);
            RefreshRuntimeState();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Debug($"Library post-launch runtime-state refresh failed: {ex.Message}");
        }
    }

    /// <summary>
    /// Scanner notes are English diagnostics ("Epic Games manifests folder was not found." when Epic
    /// is simply not installed). Appending them to the status line put untranslated noise next to
    /// the result, so they go to the log file instead.
    /// </summary>
    private static void AppendWarnings(IEnumerable<string> warnings)
    {
        foreach (string warning in warnings) LoggerService.Instance.Info($"Library scan: {warning}");
    }

    private LibraryItemViewModel CreateItemViewModel(LibraryItem item) =>
        new(item, _localization, () => _runtime.Profiles, () => _libraryService.SaveItems(Items.Select(x => x.Item)), () => _runtime.Cores);

    private void RefreshOptimizationModes()
    {
        var current = SelectedOptimizationMode ?? OptimizationMode.CpuSets;
        AvailableOptimizationModes.Clear();
        AvailableOptimizationModes.Add(new OptimizationModeOptionViewModel(OptimizationMode.CpuSets, _localization));
        AvailableOptimizationModes.Add(new OptimizationModeOptionViewModel(OptimizationMode.Affinity, _localization));
        SelectedOptimizationMode = current;
    }

    private void RefreshPriorities()
    {
        string current = _selectedPriority;
        string currentRaw = string.IsNullOrWhiteSpace(current) ? string.Empty : PriorityService.Normalize(current, allowRealtime: true);
        AvailablePriorities.Clear();
        foreach (var priority in PriorityService.GetDisplayPriorities(_localization.CurrentLanguage, _runtime.Settings.AllowRealtimePriority))
        {
            AvailablePriorities.Add(priority);
        }
        SelectedPriority = string.IsNullOrWhiteSpace(currentRaw) ? string.Empty : PriorityService.Translate(currentRaw, _localization.CurrentLanguage);
    }

    private string BuildDetectedProcessorText()
    {
        int logical = Cores.Count;
        int performance = Cores.Count(core => !core.IsThread && !core.IsECore);
        int threads = Cores.Count(core => core.IsThread);
        int efficiency = Cores.Count(core => core.IsECore);
        string topology = string.Format(_localization.T("Library.CpuInfo.Topology"), logical, performance, threads, efficiency);
        return $"{_runtime.CpuName} · {topology}";
    }

    private string BuildCurrentOptimizationProfileText()
    {
        if (SelectedItem == null)
        {
            return _localization.T("Library.NoProfile.NoSelection");
        }

        if (SelectedOptimizationProfile == null)
        {
            return _localization.T("Library.NoProfile.Description");
        }

        string mode = new OptimizationModeOptionViewModel(SelectedOptimizationProfile.OptimizationMode, _localization).DisplayName;
        string priority = PriorityService.Translate(SelectedOptimizationProfile.Priority, _localization.CurrentLanguage);
        int selectedLogicalProcessors = CountSelectedLogicalProcessors(SelectedOptimizationProfile.AffinityMask);
        return string.Format(
            _localization.T("Library.CurrentProfile.Description"),
            SelectedOptimizationProfile.DisplayName,
            ProfileService.NormalizeProcessName(SelectedOptimizationProfile.ProcessName),
            mode,
            priority,
            selectedLogicalProcessors);
    }

    private int CountSelectedLogicalProcessors(long affinityMask)
    {
        if (affinityMask == 0) return 0;
        int count = 0;
        for (int i = 0; i < Cores.Count && i < 64; i++)
        {
            if ((affinityMask & (1L << i)) != 0) count++;
        }
        return count;
    }

    private string BuildRecommendedPresetText()
    {
        var recommendation = BuildStandardCpuOptimizationRecommendation();
        string mode = _localization.T("OptimizationMode.CpuSets");
        string priority = PriorityService.Translate("Normal", _localization.CurrentLanguage);
        string details = string.Format(_localization.T("Library.CpuInfo.RecommendedPreset"), mode, priority, recommendation.SelectedLogicalProcessors);
        return details + " " + recommendation.Description;
    }

    private void LoadProfileForSelectedItem()
    {
        if (SelectedItem == null)
        {
            SelectedOptimizationProfile = null;
            ApplyUnoptimizedCpuEditorSelection();
            return;
        }

        var profile = FindProfileForSelectedItem();
        SelectedOptimizationProfile = profile;
        if (profile != null)
        {
            SelectedPriority = PriorityService.Translate(profile.Priority, _localization.CurrentLanguage);
            SelectedOptimizationMode = profile.OptimizationMode;
            ApplyMaskToCores(profile.AffinityMask);
            return;
        }

        ApplyUnoptimizedCpuEditorSelection();
    }

    private ProcessProfile? FindProfileForSelectedItem() => SelectedItem?.LinkedProfile;

    private void CreateOrUpdateProfileForSelected()
    {
        if (SelectedItem == null || string.IsNullOrWhiteSpace(SelectedItem.Item.ProcessName)) return;
        var selectedItem = SelectedItem;
        var profile = FindProfileForSelectedItem() ?? new ProcessProfile();
        PopulateProfileFromSelectedItem(profile, selectedItem, GetSelectedProfileMask());

        PersistSelectedItemProfile(profile, selectedItem);
    }

    private long GetSelectedProfileMask()
    {
        long mask = BuildSelectedCoreMask();
        return mask == 0 ? BuildAllCoreMask() : mask;
    }

    private void PopulateProfileFromSelectedItem(ProcessProfile profile, LibraryItemViewModel selectedItem, long mask)
    {
        profile.ProcessName = ProfileService.NormalizeProcessName(selectedItem.Item.ProcessName);
        profile.DisplayName = selectedItem.Item.DisplayName;
        profile.ExecutablePath = selectedItem.Item.ExecutablePath;
        profile.LibraryItemId = selectedItem.Item.Id;
        profile.AffinityMask = mask;
        profile.Priority = string.IsNullOrWhiteSpace(SelectedPriority) ? "Normal" : PriorityService.Normalize(SelectedPriority, _runtime.Settings.AllowRealtimePriority);
        profile.OptimizationMode = SelectedOptimizationMode ?? OptimizationMode.CpuSets;
        profile.IsEnabled = true;
        profile.ApplyCoreOptimization = true;
        profile.ApplyPriority = true;
        profile.Notes = $"Linked from FrameHub Library item: {selectedItem.Item.DisplayName}.";
        profile.UpdatedAt = DateTime.UtcNow;
    }

    private void PersistSelectedItemProfile(ProcessProfile profile, LibraryItemViewModel selectedItem)
    {
        _runtime.UpsertProfile(profile, replaceSameProcessName: false);
        var saved = _runtime.Profiles.FirstOrDefault(p => p.Id.Equals(profile.Id, StringComparison.OrdinalIgnoreCase));
        if (saved != null)
        {
            selectedItem.Item.LinkedProfileId = saved.Id;
            SelectedOptimizationProfile = saved;
        }
        else
        {
            SelectedOptimizationProfile = profile;
        }
        _libraryService.SaveItems(Items.Select(x => x.Item));
        RefreshRuntimeState();
        _runtime.ApplyProfileNow(saved ?? profile, force: true);
        StatusMessage = string.Format(_localization.T("Library.ProfileSaved"), selectedItem.Item.DisplayName);
        _runtime.AddActivity(StatusMessage);
    }

    private void ApplyLinkedProfile()
    {
        if (SelectedItem == null || string.IsNullOrWhiteSpace(SelectedItem.Item.ProcessName))
        {
            StatusMessage = _localization.T("Library.ProfileMissing");
            return;
        }

        // The Library-level Optimize button is intentionally destructive for the CPU profile:
        // it rebuilds the standard FrameHub preset and overwrites the current saved core-control
        // profile for this game/app instead of merely applying the old profile.
        ApplyRecommendedCpuPresetSelection();
        CreateOrUpdateProfileForSelected();

        var profile = FindProfileForSelectedItem();
        if (profile == null)
        {
            StatusMessage = _localization.T("Library.ProfileMissing");
            return;
        }

        var cs2Graphics = ApplyCs2GraphicsIfSelected();

        StatusMessage = string.Format(_localization.T("Library.ProfileApplied"), profile.ProcessName);

        string title = IsPolish ? "Optymalizacja zakończona" : "Optimization complete";
        string message = IsCs2Selected
            ? BuildCs2OptimizeDialogMessage(cs2Graphics.Applied, cs2Graphics.SkippedBecauseRunning, cs2Graphics.Message)
            : (IsPolish
                ? "Standardowy profil procesora został ponownie wygenerowany, zapisany i zastosowany dla wybranej gry lub aplikacji. Jeżeli profil już istniał, został nadpisany."
                : "The standard CPU profile was regenerated, saved, and applied for the selected game or app. If a profile already existed, it was overwritten.");

        InfoDialogRequested?.Invoke(title, cs2Graphics.SkippedBecauseRunning ? "[WARN]" + message : message);
    }

    private (bool Applied, bool SkippedBecauseRunning, string Message) ApplyCs2GraphicsIfSelected()
    {
        if (!IsCs2Selected) return (false, false, string.Empty);

        Cs2Optimization.RefreshProcessState();
        if (!Cs2Optimization.IsCs2Running)
        {
            bool applied = Cs2Optimization.ApplyCompetitiveGraphicsPreset();
            return (applied, false, Cs2Optimization.Cs2StatusMessage);
        }

        string warningMessage = IsPolish
            ? "UWAGA: CS2 był uruchomiony, więc ustawienia graficzne NIE zostały zoptymalizowane. Zamknij CS2 i kliknij Optymalizuj ponownie, żeby zastosować Preset turniejowy."
            : "WARNING: CS2 was running, so graphics settings were NOT optimized. Close CS2 and click Optimize again to apply the Competitive preset.";
        Cs2Optimization.Cs2StatusMessage = warningMessage;
        _runtime.AddActivity(warningMessage, "Warn");
        return (false, true, warningMessage);
    }

    private string BuildCs2OptimizeDialogMessage(bool graphicsApplied, bool graphicsSkippedBecauseRunning, string graphicsMessage)
    {
        string cpuMessage = IsPolish
            ? "Standardowy profil procesora został ponownie wygenerowany, zapisany i zastosowany dla CS2. Jeżeli profil kontroli rdzeni już istniał, został nadpisany."
            : "The standard CPU profile was regenerated, saved, and applied for CS2. If a core-control profile already existed, it was overwritten.";

        if (graphicsSkippedBecauseRunning)
        {
            return cpuMessage + Environment.NewLine + Environment.NewLine + graphicsMessage;
        }

        if (graphicsApplied)
        {
            string graphicsAppliedMessage = IsPolish
                ? "Ustawienia graficzne CS2 zostały zoptymalizowane według Presetu turniejowego. Rozdzielczość i tryb wyświetlania nie zostały zmienione — zostają preferencją użytkownika."
                : "CS2 graphics settings were optimized with the Competitive preset. Resolution and display mode were not changed — they remain the user's preference.";
            return cpuMessage + Environment.NewLine + Environment.NewLine + graphicsAppliedMessage;
        }

        string graphicsFailedMessage = IsPolish
            ? "Nie udało się zastosować ustawień graficznych CS2: " + graphicsMessage
            : "CS2 graphics settings could not be applied: " + graphicsMessage;
        return cpuMessage + Environment.NewLine + Environment.NewLine + graphicsFailedMessage;
    }

    private bool IsSelectedItemLaunchable()
    {
        var item = SelectedItem?.Item;
        if (item == null) return false;
        if (!string.IsNullOrWhiteSpace(item.LaunchPath)) return File.Exists(item.LaunchPath);
        return File.Exists(item.ExecutablePath);
    }

    private void LaunchSelected()
    {
        if (SelectedItem?.Item == null) return;
        var result = _launchService.Launch(SelectedItem.Item);
        if (!result.Success)
        {
            StatusMessage = result.ErrorCode switch
            {
                "executable_missing" => _localization.T("Library.ExecutableMissing"),
                "launch_target_missing" => _localization.T("Library.ExecutableMissing"),
                _ => _localization.T("Library.LaunchFailed")
            };
            return;
        }

        SchedulePostLaunchRuntimeRefresh();
    }

    private void RequestBenchmark()
    {
        if (SelectedItem?.Item is LibraryItem item) BenchmarkRequested?.Invoke(item);
    }

    private void OpenSelectedFolder()
    {
        string? folder = SelectedItem?.Item.InstallPath;
        if (string.IsNullOrWhiteSpace(folder) && !string.IsNullOrWhiteSpace(SelectedItem?.Item.ExecutablePath)) folder = Path.GetDirectoryName(SelectedItem.Item.ExecutablePath);
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder)) Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
    }

    private void SetAllCores(bool isChecked)
    {
        foreach (var core in Cores) core.IsChecked = isChecked;
    }

    private void DisableSmtThreads()
    {
        foreach (var core in Cores.Where(c => c.IsThread)) core.IsChecked = false;
    }

    private void DisableEfficiencyCores()
    {
        foreach (var core in Cores.Where(c => c.IsECore)) core.IsChecked = false;
    }


    private void ApplyUnoptimizedCpuEditorSelection()
    {
        ApplyMaskToCores(BuildAllCoreMask());
        SelectedOptimizationMode = OptimizationMode.CpuSets;
        SelectedPriority = PriorityService.Translate("Normal", _localization.CurrentLanguage);
    }

    private void ApplyRecommendedCpuPresetSelection()
    {
        var recommendation = BuildStandardCpuOptimizationRecommendation();
        ApplyMaskToCores(recommendation.AffinityMask);
        SelectedOptimizationMode = OptimizationMode.CpuSets;
        SelectedPriority = PriorityService.Translate("Normal", _localization.CurrentLanguage);
    }

    private CpuOptimizationRecommendation BuildStandardCpuOptimizationRecommendation()
    {
        long mask = BuildAllCoreMask();
        if (IsAmdProcessor()) return BuildAmdRecommendation(mask);
        if (!IsIntelProcessor()) return BuildUnrecognizedProcessorRecommendation(mask);
        return Cores.Any(core => core.IsECore)
            ? BuildHybridIntelRecommendation(mask)
            : BuildStandardIntelRecommendation(mask);
    }

    private bool IsAmdProcessor() =>
        _runtime.CpuVendor.Contains("AMD", StringComparison.OrdinalIgnoreCase)
        || _runtime.CpuName.Contains("AMD", StringComparison.OrdinalIgnoreCase)
        || _runtime.CpuName.Contains("Ryzen", StringComparison.OrdinalIgnoreCase);

    private bool IsIntelProcessor() =>
        _runtime.CpuVendor.Contains("Intel", StringComparison.OrdinalIgnoreCase)
        || _runtime.CpuName.Contains("Intel", StringComparison.OrdinalIgnoreCase)
        || _runtime.CpuName.Contains("Core", StringComparison.OrdinalIgnoreCase);

    private CpuOptimizationRecommendation BuildAmdRecommendation(long mask)
    {
        mask = RemoveSmtOrHtThreads(mask);
        mask = RemovePrimaryCoreZero(mask);
        return new CpuOptimizationRecommendation(
            mask,
            IsPolish
                ? "Dla AMD domyślnie odznacza SMT oraz główny Core 0, a priorytet procesu zostaje Normalny."
                : "For AMD, the default preset disables SMT and the primary Core 0 while keeping process priority Normal.");
    }

    private CpuOptimizationRecommendation BuildHybridIntelRecommendation(long mask)
    {
        mask = RemoveEfficiencyCores(mask);
        bool hasSmtOrHt = Cores.Any(core => core.IsThread);
        if (hasSmtOrHt) mask = RemoveSmtOrHtThreads(mask);
        string description = hasSmtOrHt
            ? IsPolish
                ? "Dla hybrydowych Intel z P/E-core i HT domyślnie odznacza rdzenie E oraz wątki HT, a priorytet procesu zostaje Normalny."
                : "For hybrid Intel CPUs with P/E-cores and HT, the default preset disables E-cores and HT threads while keeping process priority Normal."
            : IsPolish
                ? "Dla najnowszych hybrydowych Intel bez HT domyślnie odznacza rdzenie E, a priorytet procesu zostaje Normalny."
                : "For newer hybrid Intel CPUs without HT, the default preset disables E-cores while keeping process priority Normal.";
        return new CpuOptimizationRecommendation(mask, description);
    }

    private CpuOptimizationRecommendation BuildStandardIntelRecommendation(long mask)
    {
        bool hasSmtOrHt = Cores.Any(core => core.IsThread);
        mask = RemovePrimaryCoreZero(mask);
        if (hasSmtOrHt) mask = RemoveSmtOrHtThreads(mask);
        string description = hasSmtOrHt
            ? IsPolish
                ? "Dla klasycznych Intel bez podziału P/E domyślnie odznacza Core 0 oraz wątki HT, a priorytet procesu zostaje Normalny."
                : "For non-hybrid Intel CPUs, the default preset disables Core 0 and HT threads while keeping process priority Normal."
            : IsPolish
                ? "Dla klasycznych Intel bez podziału P/E domyślnie odznacza Core 0, a priorytet procesu zostaje Normalny."
                : "For non-hybrid Intel CPUs, the default preset disables Core 0 while keeping process priority Normal.";
        return new CpuOptimizationRecommendation(mask, description);
    }

    private CpuOptimizationRecommendation BuildUnrecognizedProcessorRecommendation(long mask) =>
        new(
            mask,
            IsPolish
                ? "Nie rozpoznano jednoznacznie rodziny CPU, więc domyślny preset zostawia wszystkie procesory logiczne zaznaczone i priorytet Normalny."
                : "The CPU family was not detected clearly, so the default preset keeps all logical processors selected and priority Normal.");

    private long RemoveSmtOrHtThreads(long mask)
    {
        foreach (var core in Cores.Where(core => core.IsThread && core.Index is >= 0 and < 64))
        {
            mask &= ~(1L << core.Index);
        }

        return mask;
    }

    private long RemoveEfficiencyCores(long mask)
    {
        foreach (var core in Cores.Where(core => core.IsECore && core.Index is >= 0 and < 64))
        {
            mask &= ~(1L << core.Index);
        }

        return mask;
    }

    private long RemovePrimaryCoreZero(long mask)
    {
        var coreZero = Cores.FirstOrDefault(core => core.Index == 0)
            ?? Cores.Where(core => !core.IsThread).OrderBy(core => core.Index).FirstOrDefault()
            ?? Cores.OrderBy(core => core.Index).FirstOrDefault();

        if (coreZero is { Index: >= 0 and < 64 })
        {
            mask &= ~(1L << coreZero.Index);
        }

        return mask;
    }

    private sealed record CpuOptimizationRecommendation(long AffinityMask, string Description)
    {
        public int SelectedLogicalProcessors
        {
            get
            {
                if (AffinityMask == 0) return 0;
                int count = 0;
                for (int i = 0; i < 64; i++)
                {
                    if ((AffinityMask & (1L << i)) != 0) count++;
                }

                return count;
            }
        }
    }

    private long BuildSelectedCoreMask()
    {
        long mask = 0;
        for (int i = 0; i < Cores.Count && i < 64; i++)
        {
            if (Cores[i].IsChecked) mask |= 1L << i;
        }
        return mask;
    }

    private long BuildAllCoreMask()
    {
        long mask = 0;
        for (int i = 0; i < Cores.Count && i < 64; i++) mask |= 1L << i;
        return mask;
    }

    private void ApplyMaskToCores(long mask)
    {
        for (int i = 0; i < Cores.Count && i < 64; i++) Cores[i].IsChecked = (mask & (1L << i)) != 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Cs2Optimization.Dispose();
        Items.CollectionChanged -= OnLibraryItemsChanged;
        _postLaunchRefreshCts?.Cancel();
        _postLaunchRefreshCts?.Dispose();
        _postLaunchRefreshCts = null;
    }
}
