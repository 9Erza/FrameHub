using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Logging;
using FrameHub.Core.Models;
using FrameHub.Core.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace FrameHub.App.ViewModels;

public sealed class ShellViewModel : ViewModelBase, IDisposable
{
    public event EventHandler? UiLanguageChanged;
    public event Action<string>? UserNotificationRequested;
    public event Action<UpdateCheckResult>? UpdateAvailableRequested;
    public event Action<string>? AboutRequested;
    public ICommand OpenAboutCommand { get; }
    private readonly LocalizationService _localization;
    private readonly SettingsService _settingsService;
    private readonly AppRuntimeService _runtime;
    private object _currentViewModel;
    private string _currentTitle = string.Empty;
    private string _currentKey = "Dashboard";
    private bool _disposed;
    private readonly UpdateCheckSession _updateCheckSession = new();

    private readonly DashboardViewModel _dashboardViewModel;
    private bool _sessionBarRefreshQueued;
    private readonly LibraryViewModel _libraryViewModel;
    private readonly SessionOptimizationViewModel _sessionOptimizationViewModel;
    private readonly BenchmarkViewModel _benchmarkViewModel;
    private readonly ProcessesViewModel _processesViewModel;
    private readonly ProfilesViewModel _profilesViewModel;
    private readonly HardwareViewModel _hardwareViewModel;
    private readonly LogsViewModel _logsViewModel;
    private readonly SettingsViewModel _settingsViewModel;
    private readonly Dictionary<string, object> _views;

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; }
    /// <summary>
    /// Everyday tasks, then tools, with Settings pinned under them. These projections reuse the
    /// same item instances and navigation ownership.
    /// </summary>
    public IEnumerable<NavigationItemViewModel> SidebarPrimaryItems => ItemsFor("Dashboard", "Library", "Session", "Benchmarks");
    public IEnumerable<NavigationItemViewModel> SidebarToolItems => ItemsFor("Processes", "Profiles", "Hardware", "Logs");
    public IEnumerable<NavigationItemViewModel> SidebarSettingsItems => ItemsFor("Settings");
    public string SidebarPrimaryTitle => _localization.T("Nav.Group.Primary");
    public string SidebarToolsTitle => _localization.T("Nav.Group.Tools");

    private IEnumerable<NavigationItemViewModel> ItemsFor(params string[] keys)
    {
        var byKey = new Dictionary<string, NavigationItemViewModel>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in NavigationItems) byKey[item.Key] = item;
        foreach (string key in keys)
        {
            if (byKey.TryGetValue(key, out var item)) yield return item;
        }
    }

    public string CurrentKey => _currentKey;
    public ICommand NavigateCommand { get; }
    public ICommand OpenRepositoryCommand { get; }
    public ICommand OpenAuthorCommand { get; }
    public ICommand OpenWebsiteCommand { get; }
    public ICommand OpenStudioCommand { get; }
    public string StudioLabel => _localization.T("Footer.Studio");
    public ICommand OpenSupportCommand { get; }

    public AppRuntimeService Runtime => _runtime;
    public LocalizationService Localization => _localization;
    public SettingsViewModel Settings => _settingsViewModel;

    public string AppName { get; } = "FrameHub";
    public string AppVersion { get; } = new AppInfo().Version;
    public string AboutTooltip => _localization.T("Shell.About");
    public string MinimizeTooltip => _localization.T("Window.Minimize");
    public string MaximizeRestoreTooltip => _localization.T("Window.MaximizeRestore");
    public string CloseTooltip => _localization.T("Window.Close");
    public string RepositoryTooltip => _localization.T("Footer.Repository");
    public string AuthorTooltip => _localization.T("Footer.Author");
    public string AuthorLabel => _localization.T("Footer.AuthorLabel");
    public string WebsiteTooltip => _localization.T("Footer.Website");
    public string SupportTooltip => _localization.T("Footer.Support");
    public string TrayOpenText => _localization.T("Tray.Open");
    public string TrayGoToText => _localization.T("Tray.GoTo");
    public string TrayDashboardText => _localization.T("Tray.Dashboard");
    public string TrayGamesOptimizationText => _localization.T("Tray.GamesOptimization");
    public string TrayBenchmarksText => _localization.T("Tray.Benchmarks");
    public string TrayHardwareText => _localization.T("Tray.Hardware");
    public string TraySettingsText => _localization.T("Tray.Settings");
    public string TrayRestartText => _localization.T("Tray.Restart");
    public string TrayExitText => _localization.T("Tray.Exit");
    public string ProjectVersionLabel => $"FrameHub {AppVersion}";
    public string AboutEntryText => $"{ProjectVersionLabel} · {_localization.T("Shell.About.Short")}";

    public object CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    /// <summary>One session bar under every page.</summary>
    public SessionBarViewModel SessionBar { get; }

    public string CurrentTitle
    {
        get => _currentTitle;
        private set => SetProperty(ref _currentTitle, value);
    }

    public ShellViewModel()
    {
        _runtime = new AppRuntimeService();
        _settingsService = _runtime.SettingsService;
        _localization = new LocalizationService(_settingsService);
        _libraryViewModel = new LibraryViewModel(_localization, _runtime);
        _sessionOptimizationViewModel = new SessionOptimizationViewModel(_localization, _runtime);
        SessionBar = new SessionBarViewModel(_localization, _runtime, () => _sessionOptimizationViewModel.IsAutoArmed);
        SessionBar.NavigationRequested = key => Navigate(key);
        _sessionOptimizationViewModel.PropertyChanged += OnSessionPagePropertyChanged;
        _sessionOptimizationViewModel.NavigationRequested = key => Navigate(key);
        // One chosen game: the bar and the session page follow each other.
        SessionBar.SelectGame(_sessionOptimizationViewModel.SelectedGame?.Id);
        SessionBar.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SessionBarViewModel.SelectedGame))
                _sessionOptimizationViewModel.SelectGame(SessionBar.SelectedGame?.Id);
        };
        _dashboardViewModel = new DashboardViewModel(_localization, _runtime, SessionBar);
        _benchmarkViewModel = new BenchmarkViewModel(_localization, _runtime);
        _processesViewModel = new ProcessesViewModel(_localization, _runtime);
        _profilesViewModel = new ProfilesViewModel(_localization, _runtime);
        _hardwareViewModel = new HardwareViewModel(_localization, _runtime);
        _logsViewModel = new LogsViewModel(_localization, _runtime);
        _settingsViewModel = new SettingsViewModel(_localization, _runtime);

        _localization.LanguageChanged += OnLanguageChanged;
        _runtime.WatcherStateChanged += OnWatcherStateChanged;
        _runtime.ProfilesChanged += OnProfilesChanged;
        _benchmarkViewModel.PropertyChanged += OnBenchmarkPropertyChanged;
        _libraryViewModel.Items.CollectionChanged += OnLibraryItemsChanged;

        NavigationItems = CreateNavigationItems(_localization);

        _views = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
        {
            ["Dashboard"] = _dashboardViewModel,
            ["Library"] = _libraryViewModel,
            ["Session"] = _sessionOptimizationViewModel,
            ["Benchmarks"] = _benchmarkViewModel,
            ["Processes"] = _processesViewModel,
            ["Profiles"] = _profilesViewModel,
            ["Hardware"] = _hardwareViewModel,
            ["Settings"] = _settingsViewModel,
            ["Logs"] = _logsViewModel
        };

        NavigateCommand = new RelayCommand(parameter => Navigate(parameter?.ToString() ?? "Dashboard"));
        OpenRepositoryCommand = new RelayCommand(_ => OpenExternalLink(FrameHubExternalLink.Repository));
        OpenAuthorCommand = new RelayCommand(_ => OpenExternalLink(FrameHubExternalLink.Author));
        OpenWebsiteCommand = new RelayCommand(_ => OpenExternalLink(FrameHubExternalLink.Website));
        OpenStudioCommand = new RelayCommand(_ => OpenExternalLink(FrameHubExternalLink.Studio));
        OpenSupportCommand = new RelayCommand(_ => OpenExternalLink(FrameHubExternalLink.Support));
        OpenAboutCommand = new RelayCommand(_ => ShowAbout());

        _libraryViewModel.BenchmarkRequested += OnLibraryBenchmarkRequested;
        _profilesViewModel.CreateFirstProfileRequested += OnCreateFirstProfileRequested;
        _runtime.RuntimeStateChanged += OnRuntimeStateChanged;
        _benchmarkViewModel.UserNotificationRequested += OnBenchmarkUserNotification;
        _benchmarkViewModel.LogsRequested = () => Navigate("Logs");
        _dashboardViewModel.BenchmarkNavigationRequested = () => Navigate("Benchmarks");
        _dashboardViewModel.LibraryNavigationRequested = () => Navigate("Library");
        _dashboardViewModel.NavigationRequested = key => Navigate(key);
        _dashboardViewModel.Hero.BenchmarkRequested = OnLibraryBenchmarkRequested;
        _dashboardViewModel.Hero.SettingsRequested = OnGameSettingsRequested;
        _hardwareViewModel.StorageSettingsRequested = OnStorageSettingsRequested;
        _dashboardViewModel.IsBenchmarkEngineReady = _benchmarkViewModel.EngineReady;

        _currentViewModel = _dashboardViewModel;
        UpdateLibraryBadge();
        UpdateProfilesBadge();
        Navigate("Dashboard");
    }

    private static ObservableCollection<NavigationItemViewModel> CreateNavigationItems(LocalizationService localization) => new()
    {
        new(localization) { Key = "Dashboard", TitleKey = "Nav.Dashboard", Icon = "\uE80F" },
        new(localization) { Key = "Library", TitleKey = "Nav.Library", Icon = "\uE8F1" },
        new(localization) { Key = "Session", TitleKey = "Nav.Session", Icon = "\uE945" },
        new(localization) { Key = "Benchmarks", TitleKey = "Nav.Benchmarks", Icon = "\uE9D2" },
        new(localization) { Key = "Processes", TitleKey = "Nav.CoreControl", Icon = "\uE950" },
        new(localization) { Key = "Profiles", TitleKey = "Nav.ProfilesRules", Icon = "\uE9E9" },
        new(localization) { Key = "Hardware", TitleKey = "Nav.Hardware", Icon = "\uE9D9" },
        new(localization) { Key = "Logs", TitleKey = "Nav.Logs", Icon = "\uE8A5" },
        new(localization) { Key = "Settings", TitleKey = "Nav.Settings", Icon = "\uE713" }
    };

    private void UpdateLibraryBadge()
    {
        var library = NavigationItems.FirstOrDefault(item => item.Key == "Library");
        if (library is null)
        {
            return;
        }

        int count = _libraryViewModel.Items.Count;
        library.CountBadge = count > 0 ? count.ToString(CultureInfo.CurrentCulture) : string.Empty;
    }

    private void UpdateProfilesBadge()
    {
        var profiles = NavigationItems.FirstOrDefault(item => item.Key == "Profiles");
        if (profiles is null)
        {
            return;
        }

        int total = _runtime.Profiles.Count;
        profiles.CountBadge = total > 0 ? total.ToString(CultureInfo.CurrentCulture) : string.Empty;
    }

    private void ShowAbout()
    {
        AboutRequested?.Invoke(_localization.T("Shell.About.Title"));
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        _runtime.ReloadSettings();
        _runtime.RefreshActivityLanguage();
        _settingsViewModel.ReloadFromRuntime();
        RefreshTexts();
        UiLanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnWatcherStateChanged(object? sender, EventArgs e)
    {
        UpdateProfilesBadge();
    }

    private void OnProfilesChanged(object? sender, EventArgs e)
    {
        _dashboardViewModel.RefreshTexts();
        _libraryViewModel.RefreshTexts();
        UpdateProfilesBadge();
    }

    private void OnBenchmarkPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BenchmarkViewModel.EngineReady) or nameof(BenchmarkViewModel.EngineStatus))
        {
            _dashboardViewModel.IsBenchmarkEngineReady = _benchmarkViewModel.EngineReady;
        }
    }

    private void OnLibraryItemsChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        UpdateLibraryBadge();
        // A rescan raises one event per item; the bar re-reads the library once.
        if (_sessionBarRefreshQueued) return;
        _sessionBarRefreshQueued = true;
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(() =>
        {
            _sessionBarRefreshQueued = false;
            _ = SessionBar.RefreshAsync();
        });
    }

    private void OnSessionPagePropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionOptimizationViewModel.SelectedGame))
        {
            SessionBar.SelectGame(_sessionOptimizationViewModel.SelectedGame?.Id);
        }

        if (e.PropertyName is nameof(SessionOptimizationViewModel.AutoModeEnabled) or nameof(SessionOptimizationViewModel.IsAutoArmed))
        {
            SessionBar.Present();
        }
    }

    private void OnLibraryBenchmarkRequested(FrameHub.Core.Models.Library.LibraryItem item)
    {
        _benchmarkViewModel.Preselect(item);
        Navigate("Benchmarks");
    }

    // The storage sensor switch lives with the other advanced settings.
    private void OnStorageSettingsRequested()
    {
        _settingsViewModel.SelectedSettingsCategoryIndex = 5;
        Navigate("Settings");
    }

    private void OnGameSettingsRequested(FrameHub.Core.Models.Library.LibraryItem item)
    {
        Navigate("Library");
        _libraryViewModel.SelectedItem = _libraryViewModel.Items.FirstOrDefault(x => x.Id == item.Id);
    }

    // Game CPU settings are created in the Library (one place for games); Processes & CPU stays for
    // one-off changes and non-game programs.
    private void OnCreateFirstProfileRequested() => Navigate("Library");

    private void OnRuntimeStateChanged(object? sender, EventArgs e) => _benchmarkViewModel.RefreshHotkeyStatus();

    private void OnBenchmarkUserNotification(string message) => UserNotificationRequested?.Invoke(message);

    private void RefreshTexts()
    {
        foreach (var item in NavigationItems) item.RefreshTexts();

        SessionBar.Present();
        _dashboardViewModel.RefreshTexts();
        _libraryViewModel.RefreshTexts();
        _sessionOptimizationViewModel.RefreshTexts();
        _benchmarkViewModel.RefreshTexts();
        _processesViewModel.RefreshTexts();
        _profilesViewModel.RefreshTexts();
        _hardwareViewModel.RefreshTexts();
        _logsViewModel.RefreshTexts();
        _settingsViewModel.RefreshTexts();

        Navigate(_currentKey);

        OnPropertyChanged(nameof(AboutTooltip));
        UpdateLibraryBadge();
        UpdateProfilesBadge();
        OnPropertyChanged(nameof(MinimizeTooltip));
        OnPropertyChanged(nameof(MaximizeRestoreTooltip));
        OnPropertyChanged(nameof(CloseTooltip));
        OnPropertyChanged(nameof(SidebarPrimaryTitle));
        OnPropertyChanged(nameof(SidebarToolsTitle));
        OnPropertyChanged(nameof(AboutEntryText));
        OnPropertyChanged(nameof(RepositoryTooltip));
        OnPropertyChanged(nameof(AuthorTooltip));
        OnPropertyChanged(nameof(AuthorLabel));
        OnPropertyChanged(nameof(WebsiteTooltip));
        OnPropertyChanged(nameof(SupportTooltip));
        OnPropertyChanged(nameof(TrayOpenText));
        OnPropertyChanged(nameof(TrayGoToText));
        OnPropertyChanged(nameof(TrayDashboardText));
        OnPropertyChanged(nameof(TrayGamesOptimizationText));
        OnPropertyChanged(nameof(TrayBenchmarksText));
        OnPropertyChanged(nameof(TrayHardwareText));
        OnPropertyChanged(nameof(TraySettingsText));
        OnPropertyChanged(nameof(TrayRestartText));
        OnPropertyChanged(nameof(TrayExitText));
    }

    private void OpenExternalLink(FrameHubExternalLink link)
    {
        if (!ExternalLinkService.TryOpen(link))
        {
            _runtime.AddActivity(_localization.T("Footer.OpenFailed"), "Warn");
        }
    }

    public void NavigateTo(string key) => Navigate(key);

    private void Navigate(string key)
    {
        if (!_views.TryGetValue(key, out var viewModel))
        {
            key = "Dashboard";
            viewModel = _dashboardViewModel;
        }

        ApplyPageLifecycle(_currentKey, key);

        _currentKey = key;

        foreach (var item in NavigationItems)
        {
            item.IsSelected = item.Key.Equals(key, StringComparison.OrdinalIgnoreCase);
        }

        CurrentViewModel = viewModel;
        OnPropertyChanged(nameof(CurrentKey));
        CurrentTitle = GetPageTitle(viewModel, key);
    }

    /// <summary>Starts the work of the page being entered and stops the work of the page being left.</summary>
    private void ApplyPageLifecycle(string previous, string next)
    {
        void Track(string page, Action enter, Action? leave = null)
        {
            bool isPrevious = IsPage(previous, page), isNext = IsPage(next, page);
            if (isNext && !isPrevious) enter();
            else if (isPrevious && !isNext) leave?.Invoke();
        }

        Track("Library", () =>
        {
            _libraryViewModel.SelectedItem = null;
            // One bounded runtime-status refresh per Library activation; no rescan, no timer.
            _libraryViewModel.Activate();
        },
        // Game names, icons and launchability are edited in the Library.
        () => _ = SessionBar.RefreshAsync());
        // Games added or edited in the Library since startup; also what automation watches.
        Track("Session", _sessionOptimizationViewModel.ReloadGames);
        Track("Processes", _processesViewModel.Start, _processesViewModel.Stop);
        Track("Benchmarks", _benchmarkViewModel.Activate, _benchmarkViewModel.Deactivate);
        Track("Hardware", _hardwareViewModel.Activate, _hardwareViewModel.Deactivate);
        if (IsPage(next, "Dashboard")) _dashboardViewModel.ActivateGamingSection();
        else if (IsPage(previous, "Dashboard")) _dashboardViewModel.DeactivateGamingSection();
    }

    private static bool IsPage(string key, string page) => key.Equals(page, StringComparison.OrdinalIgnoreCase);

    private static string GetPageTitle(object viewModel, string key) => viewModel switch
    {
        DashboardViewModel page => page.Title,
        LibraryViewModel page => page.Title,
        SessionOptimizationViewModel page => page.Title,
        BenchmarkViewModel page => page.Title,
        ProcessesViewModel page => page.Title,
        ProfilesViewModel page => page.Title,
        HardwareViewModel page => page.Title,
        SettingsViewModel page => page.Title,
        LogsViewModel page => page.Title,
        _ => key
    };

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DetachEventHandlers();
        DisposeViewModels();
        _runtime.Dispose();
    }

    private void DetachEventHandlers()
    {
        _localization.LanguageChanged -= OnLanguageChanged;
        _runtime.WatcherStateChanged -= OnWatcherStateChanged;
        _runtime.ProfilesChanged -= OnProfilesChanged;
        _runtime.RuntimeStateChanged -= OnRuntimeStateChanged;
        _benchmarkViewModel.PropertyChanged -= OnBenchmarkPropertyChanged;
        _benchmarkViewModel.UserNotificationRequested -= OnBenchmarkUserNotification;
        _libraryViewModel.Items.CollectionChanged -= OnLibraryItemsChanged;
        _libraryViewModel.BenchmarkRequested -= OnLibraryBenchmarkRequested;
        _sessionOptimizationViewModel.PropertyChanged -= OnSessionPagePropertyChanged;
        _profilesViewModel.CreateFirstProfileRequested -= OnCreateFirstProfileRequested;
    }

    private void DisposeViewModels()
    {
        _dashboardViewModel.Dispose();
        SessionBar.Dispose();
        _sessionOptimizationViewModel.Dispose();
        _benchmarkViewModel.Dispose();
        _processesViewModel.Dispose();
        _hardwareViewModel.Dispose();
        _libraryViewModel.Dispose();
        _profilesViewModel.Dispose();
        _logsViewModel.Dispose();
        _settingsViewModel.Dispose();
    }

    public async Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        await ShutdownAsync(cancellationToken, AppRuntimeService.DefaultShutdownBudget).ConfigureAwait(false);
    }

    /// <summary>
    /// Cooperative shutdown under a total wall-clock <paramref name="totalBudget"/>
    /// shared with the window deadline. The benchmark phase observes
    /// <paramref name="cancellationToken"/>; the remaining budget is then handed
    /// to the runtime shutdown so a stuck session drain cannot silently exceed
    /// the deadline (REA F2). The window is closed by the caller when the
    /// deadline expires regardless — fail-safe, never a blind kill.
    /// </summary>
    public async Task ShutdownAsync(CancellationToken cancellationToken, TimeSpan totalBudget)
    {
        LoggerService.Instance.Info("Shell shutdown initiated.");
        var stopwatch = Stopwatch.StartNew();
        try
        {
            await _benchmarkViewModel.CancelAndWaitForCleanupAsync(cancellationToken).ConfigureAwait(false);
            LoggerService.Instance.Info("Benchmark shutdown cleanup completed.");
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Warn($"Benchmark shutdown cleanup error: {ex.Message}");
        }

        try
        {
            DetachEventHandlers();
            DisposeViewModels();

            TimeSpan remaining = totalBudget - stopwatch.Elapsed;
            await _runtime.ShutdownAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, cancellationToken).ConfigureAwait(false);
            _disposed = true;
            LoggerService.Instance.Info("Shell disposal completed.");
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Warn($"Shell disposal error: {ex.Message}");
        }
    }

    public async Task HandleBenchmarkHotkeyAsync()
    {
        try
        {
            await _benchmarkViewModel.HandleGlobalHotkeyAsync();
        }
        catch (Exception ex)
        {
            _runtime.AddActivity($"{_localization.T("Benchmark.Hotkey.CouldNotStart")}: {ex.Message}", "Error");
            UserNotificationRequested?.Invoke(_localization.T("Benchmark.Hotkey.CouldNotStart"));
        }
    }

    public void ReportBenchmarkHotkeyRegistrationFailure() => _settingsViewModel.ReportBenchmarkHotkeyRegistrationFailure();

    /// <summary>
    /// Runs the once-per-process automatic update check. Silent unless an update is available.
    /// Triggered only when the main window is actually presented (never during hidden/tray/minimized startup).
    /// </summary>
    public async Task RunAutomaticUpdateCheckIfEligibleAsync()
    {
        if (_disposed) return;
        UpdateCheckResult? result = await _updateCheckSession.TryRunAutomaticCheckAsync(_runtime.Settings.CheckForUpdates);
        if (result is not null && UpdateCheckSession.ShouldPresentUpdateDialog(result))
        {
            UpdateAvailableRequested?.Invoke(result);
        }
    }
}
