using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Models.SessionOptimization;
using FrameHub.Core.Services.SessionOptimization;
using FrameHub.Core.Services.Library;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services.Benchmarking;

namespace FrameHub.App.ViewModels;

public sealed class DashboardViewModel : ViewModelBase, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly AppRuntimeService _runtime;
    private readonly SessionOptimizationSettingsService _sessionSettingsService = new();
    private readonly LibraryService _libraryService = new();
    private readonly BenchmarkStorageService _benchmarkStorage = new();
    private ActiveSessionState? _gamingSession;
    private readonly Dispatcher _uiDispatcher;
    private bool _disposed;
    private readonly bool _ownsSessionBar;
    public Action? BenchmarkNavigationRequested { get; set; }
    public Action? LibraryNavigationRequested { get; set; }
    public Action<string>? NavigationRequested { get; set; }
    public ICommand OpenBenchmarksCommand { get; }
    public ICommand NavigateLibraryCommand { get; }
    public ICommand NavigateSessionCommand { get; }
    public ICommand NavigateMetricCommand { get; }
    public ICommand NavigateLogsCommand { get; }

    public string Title => _localization.T("Dashboard.Title");
    public string Subtitle => _localization.T("Dashboard.Subtitle");
    public string RecentActivityTitle => _localization.T("Dashboard.RecentActivity.Title");

    public string SystemOverviewTitle => _localization.T("Dashboard.SystemOverview.Title");
    public string SessionStateValue { get; private set; } = string.Empty;
    public string SessionStateDetail { get; private set; } = string.Empty;
    public string SessionAutomationText { get; private set; } = string.Empty;
    public string ProfileMonitorText { get; private set; } = string.Empty;
    public string LastProfileText { get; private set; } = string.Empty;
    public string LoggingText { get; private set; } = string.Empty;
    public string LoggingTitle => _localization.T("Dashboard.Logging.Title");
    public string LatestBenchmarkTitle => _localization.T("Dashboard.Benchmark.Title");
    public string LatestBenchmarkGame { get; private set; } = string.Empty;
    public string LatestBenchmarkResult { get; private set; } = string.Empty;
    public string OpenBenchmarksText => _localization.T("Dashboard.Benchmark.Open");

    private bool _isBenchmarkEngineReady = true;

    /// <summary>
    /// Pushed by the shell from the benchmark owner; dashboard never probes the engine itself.
    /// </summary>
    public bool IsBenchmarkEngineReady
    {
        get => _isBenchmarkEngineReady;
        set
        {
            if (SetProperty(ref _isBenchmarkEngineReady, value))
            {
                OnPropertyChanged(nameof(BenchmarkEngineBadgeText));
            }
        }
    }

    public string BenchmarkEngineBadgeText => _isBenchmarkEngineReady
        ? _localization.T("Dashboard.Benchmark.EngineReady")
        : _localization.T("Dashboard.Benchmark.EngineDown");
    public string HeroNoGamesDetail => _localization.T("Dashboard.Hero.NoGamesDetail");
    public string OpenLibraryText => _localization.T("Dashboard.Empty.OpenLibrary");
    public string ConfigureSessionText => _localization.T("Dashboard.Empty.ConfigureSession");
    public string TopProcessesTitle => _localization.T("Dashboard.TopProcesses.Title");
    public string TopProcessesHint => _localization.T("Dashboard.TopProcesses.Hint");
    public string TopProcessesEmpty => _localization.T("Dashboard.TopProcesses.Empty");
    public string TopProcessesOpenText => _localization.T("Dashboard.TopProcesses.Open");
    public string OpenLogsText => _localization.T("Dashboard.OpenLogs");
    public string OpenEngineLogText => _localization.T("Dashboard.OpenEngineLog");
    public string OpenActivityLogText => _localization.T("Dashboard.OpenActivityLog");
    public string RecentActivityCountText => string.Format(_localization.T("Dashboard.RecentActivity.Count"), Activity.Count);

    /// <summary>Neutral dot for metrics that are idle or empty (matches BrushTextMuted).</summary>
    private const string MutedAccent = "#A8B8BB";

    public bool IsLiveActive => _gamingSession?.IsActive == true;
    public string ActivityLiveBadgeText => IsLiveActive
        ? _localization.T("Status.Live")
        : string.Format(_localization.T("Dashboard.Monitor.IdleBadge"), _runtime.Profiles.Count(p => p.IsEnabled));

    public ObservableCollection<MetricCardViewModel> Metrics { get; } = new();
    public ObservableCollection<ActivityItemViewModel> Activity => _runtime.Activity;

    /// <summary>
    /// Last three activity entries for the dashboard preview. Full log lives in Logs view.
    /// </summary>
    public ObservableCollection<ActivityItemViewModel> RecentActivity { get; } = new();

    /// <summary>
    /// Display-only preview of the busiest processes (same sampler as Processes view, no mutation).
    /// </summary>
    public ObservableCollection<TopProcessRow> TopProcesses { get; } = new();
    public bool HasTopProcesses => TopProcesses.Count > 0;

    public sealed class TopProcessRow
    {
        public required string Name { get; init; }
        public required string Detail { get; init; }
        public required string CpuText { get; init; }
        public required string MemoryText { get; init; }
        public required double CpuRatio { get; init; }
    }

    /// <summary>The chosen game and its state come from the session bar; the dashboard only shows them.</summary>
    public SessionBarViewModel SessionBar { get; }
    public string RunningText => _localization.T("Dashboard.Gaming.Running");

    public DashboardViewModel(LocalizationService localization, AppRuntimeService runtime, SessionBarViewModel? sessionBar = null)
    {
        _localization = localization;
        _runtime = runtime;
        _ownsSessionBar = sessionBar is null;
        SessionBar = sessionBar ?? new SessionBarViewModel(localization, runtime);
        _uiDispatcher = Dispatcher.CurrentDispatcher;
        OpenBenchmarksCommand = new RelayCommand(_ => BenchmarkNavigationRequested?.Invoke());
        NavigateLibraryCommand = new RelayCommand(_ =>
        {
            if (NavigationRequested is not null) NavigationRequested("Library");
            else LibraryNavigationRequested?.Invoke();
        });
        NavigateLogsCommand = new RelayCommand(key => NavigationRequested?.Invoke("Logs"));
        NavigateSessionCommand = new RelayCommand(_ => NavigationRequested?.Invoke("Session"));
        NavigateMetricCommand = new RelayCommand(key => NavigationRequested?.Invoke(key?.ToString() ?? "Dashboard"));
        _runtime.WatcherStateChanged += OnRuntimePresentationChanged;
        _runtime.RuntimeStateChanged += OnRuntimePresentationChanged;
        _runtime.ProfilesChanged += OnRuntimePresentationChanged;
        _runtime.Activity.CollectionChanged += OnActivityCollectionChanged;
        RefreshRecentActivity();
        _runtime.SessionOptimizationCoordinator.SessionStateChanged += OnCoordinatorSessionStateChanged;
        _gamingSession = _runtime.SessionOptimizationCoordinator.ActiveSession;
        RefreshTexts();
    }

    public void ActivateGamingSection()
    {
        RefreshSessionPresentation();
        _ = SessionBar.RefreshAsync();
        _ = RefreshTopProcessesAsync();
    }

    private void OnCoordinatorSessionStateChanged(object? sender, ActiveSessionState? session)
    {
        if (_disposed) return;
        DispatchIfRequired(() =>
        {
            if (_disposed) return;
            _gamingSession = session;
            RefreshSessionPresentation();
            OnPropertyChanged(nameof(IsLiveActive));
            OnPropertyChanged(nameof(ActivityLiveBadgeText));
        });
    }

    /// <summary>
    /// Marshals coordinator callbacks onto the thread that created this view-model.
    /// Same contract as <c>SessionOptimizationViewModel</c>: the event fires on the
    /// caller's thread (ThreadPool after <c>ConfigureAwait(false)</c> or Companion
    /// Kestrel threads), while the bound WPF controls require UI-thread updates.
    /// </summary>
    private void DispatchIfRequired(Action action) => UiThreadDispatch.Post(action, _uiDispatcher);

    /// <summary>
    /// One bounded observation snapshot for the Top-CPU preview. Display only — never a mutation input.
    /// </summary>
    public async Task RefreshTopProcessesAsync()
    {
        try
        {
            var snapshot = await _runtime.ProcessScanner.ScanUserProcessesAsync().ConfigureAwait(false);
            // CPU usage is a delta between two samples. On the first visit there is no earlier
            // sample, so every row read 0%; take one more sample shortly after instead.
            if (snapshot.Groups.Count > 0 && snapshot.Groups.All(group => group.CpuUsagePercent <= 0))
            {
                await Task.Delay(TimeSpan.FromMilliseconds(750)).ConfigureAwait(false);
                if (_disposed) return;
                snapshot = await _runtime.ProcessScanner.ScanUserProcessesAsync().ConfigureAwait(false);
            }

            // FrameHub itself is left out: the preview answers "what else is loading the PC";
            // the full Processes & CPU table still lists it.
            int ownProcessId = Environment.ProcessId;
            var top = snapshot.Groups
                .Where(group => !group.Instances.Any(instance => instance.ProcessId == ownProcessId))
                .OrderByDescending(group => group.CpuUsagePercent)
                .Take(3)
                .Select(group => new TopProcessRow
                {
                    Name = group.Name,
                    Detail = string.Format(
                        _localization.UiCulture,
                        _localization.T("Dashboard.TopProcesses.RowDetail"),
                        group.FirstProcessId,
                        group.InstanceCount),
                    CpuText = string.Format(_localization.UiCulture, "{0:N1}%", group.CpuUsagePercent),
                    MemoryText = FormatMegabytes(group.TotalMemoryBytes),
                    CpuRatio = Math.Clamp(group.CpuUsagePercent / 100.0, 0.0, 1.0)
                })
                .ToList();
            DispatchIfRequired(() =>
            {
                if (_disposed) return;
                TopProcesses.Clear();
                foreach (var row in top)
                {
                    TopProcesses.Add(row);
                }

                OnPropertyChanged(nameof(HasTopProcesses));
            });
        }
        catch
        {
            // Observation unavailable; keep the last preview (possibly empty).
        }
    }

    private string FormatMegabytes(long bytes)
    {
        double megabytes = bytes / 1048576.0;
        return string.Format(_localization.UiCulture, "{0:N0} MB", megabytes);
    }

    public void RefreshTexts()
    {
        var snapshot = CaptureDashboardSnapshot();
        RefreshLatestBenchmark();
        RefreshStatusTexts(snapshot);
        RebuildMetrics(snapshot);

        foreach (string property in LocalizedProperties)
        {
            OnPropertyChanged(property);
        }
    }

    /// <summary>Session state and automation lines, which change while the dashboard is alive.</summary>
    private void RefreshSessionPresentation()
    {
        var snapshot = CaptureDashboardSnapshot();
        RefreshStatusTexts(snapshot);
        RebuildMetrics(snapshot);
        OnPropertyChanged(nameof(SessionStateValue));
        OnPropertyChanged(nameof(SessionStateDetail));
        OnPropertyChanged(nameof(SessionAutomationText));
    }

    private DashboardSnapshot CaptureDashboardSnapshot()
    {
        SessionOptimizationSettings sessionSettings = _sessionSettingsService.Load();
        ActiveSessionState? activeSession = _runtime.SessionOptimizationCoordinator.ActiveSession;
        return new DashboardSnapshot(
            activeSession,
            sessionSettings.AutoModeEnabled,
            sessionSettings.AutoEnabledGameIds.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            _runtime.Profiles.Count(p => p.IsEnabled),
            _runtime.Profiles.Count,
            _libraryService.LoadItems().Count);
    }

    private void RefreshLatestBenchmark()
    {
        BenchmarkHistoryEntry? latestBenchmark = _benchmarkStorage.EnumerateSessions().Sessions
            .FirstOrDefault(entry => entry.Metadata.Status == BenchmarkSessionStatus.Completed && entry.Summary?.PrimaryPresentedMetrics is not null);
        LatestBenchmarkGame = latestBenchmark?.Metadata.Game.DisplayName ?? _localization.T("Dashboard.Benchmark.Empty");
        LatestBenchmarkResult = latestBenchmark?.Summary?.PrimaryPresentedMetrics is { } metrics
            ? string.Format(_localization.UiCulture, _localization.T("Dashboard.Benchmark.Result"), metrics.AverageFps, metrics.OnePercentLowFps, latestBenchmark.Metadata.StartUtc.ToLocalTime())
            : _localization.T("Dashboard.Benchmark.EmptyDetail");
    }

    private void RefreshStatusTexts(DashboardSnapshot snapshot)
    {
        SessionStateValue = snapshot.IsSessionActive
            ? _localization.T("Dashboard.SessionState.ValueActive")
            : _localization.T("Dashboard.SessionState.ValueInactive");

        SessionStateDetail = snapshot.IsSessionActive
            ? string.Format(
                _localization.T("Dashboard.SessionState.DetailActive"),
                string.IsNullOrWhiteSpace(snapshot.ActiveSession?.GameName) ? _localization.T("Dashboard.UnknownGame") : snapshot.ActiveSession!.GameName,
                snapshot.ActiveSession?.SuspendedProcesses.Count ?? 0)
            : _localization.T("Dashboard.SessionState.DetailInactive");

        SessionAutomationText = snapshot.AutoModeEnabled
            ? string.Format(_localization.T("Dashboard.SessionAutomation.Enabled"), snapshot.AutoGames)
            : _localization.T("Dashboard.SessionAutomation.Disabled");

        ProfileMonitorText = _runtime.IsProfileWatcherActive
            ? string.Format(_localization.T("Dashboard.ProfileMonitor.Active"), snapshot.EnabledProfiles)
            : _localization.T("Dashboard.ProfileMonitor.Disabled");

        LastProfileText = string.IsNullOrWhiteSpace(_runtime.LastAppliedProfile)
            ? _localization.T("Dashboard.LastProfile.None")
            : string.Format(_localization.T("Dashboard.LastProfile.Value"), _runtime.LastAppliedProfile);

        LoggingText = _runtime.Settings.LogEnabled
            ? _localization.T("Dashboard.Logging.Enabled")
            : _localization.T("Dashboard.Logging.Disabled");
    }

    private void RebuildMetrics(DashboardSnapshot snapshot)
    {
        Metrics.Clear();
        Metrics.Add(CreateWatcherMetric(snapshot));
        Metrics.Add(CreateSessionMetric(snapshot));
        Metrics.Add(CreateProfilesMetric(snapshot));
        Metrics.Add(CreateLibraryMetric(snapshot));
    }

    private MetricCardViewModel CreateWatcherMetric(DashboardSnapshot snapshot) => new()
    {
        Title = _localization.T("Metric.BackgroundWatcher.Title"),
        Value = !_runtime.IsProfileWatcherActive ? _localization.T("Metric.BackgroundWatcher.ValueOff")
            : snapshot.EnabledProfiles > 0 ? _localization.T("Metric.BackgroundWatcher.ValueActive") : _localization.T("Metric.BackgroundWatcher.ValueIdle"),
        Detail = string.Format(_localization.T("Metric.BackgroundWatcher.Detail"), snapshot.EnabledProfiles, snapshot.TotalProfiles),
        Accent = _runtime.IsProfileWatcherActive && snapshot.EnabledProfiles > 0 ? "#48C998" : MutedAccent,
        TargetKey = "Profiles"
    };

    private MetricCardViewModel CreateSessionMetric(DashboardSnapshot snapshot) => new()
    {
        Title = _localization.T("Metric.SessionOptimization.Title"),
        Value = snapshot.IsSessionActive ? _localization.T("Metric.SessionOptimization.ValueActive") : _localization.T("Metric.SessionOptimization.ValueReady"),
        Detail = snapshot.AutoModeEnabled
            ? string.Format(_localization.T("Metric.SessionOptimization.DetailAuto"), snapshot.AutoGames)
            : _localization.T("Metric.SessionOptimization.DetailManual"),
        // Amber is the action colour; an inactive session is a neutral state, not a warning.
        Accent = snapshot.IsSessionActive ? "#48C998" : MutedAccent,
        TargetKey = "Session"
    };

    private MetricCardViewModel CreateProfilesMetric(DashboardSnapshot snapshot) => new()
    {
        Title = _localization.T("Metric.Profiles.Title"),
        Value = snapshot.TotalProfiles.ToString(_localization.UiCulture),
        Detail = string.IsNullOrWhiteSpace(_runtime.LastAppliedProfile) ? _localization.T("Metric.Profiles.Detail") : _runtime.LastAppliedProfile,
        Accent = snapshot.TotalProfiles > 0 ? "#7FA8D9" : MutedAccent,
        TargetKey = "Profiles"
    };

    private MetricCardViewModel CreateLibraryMetric(DashboardSnapshot snapshot) => new()
    {
        Title = _localization.T("Dashboard.LibraryMetric.Title"),
        Value = snapshot.LibraryGames.ToString(_localization.UiCulture),
        Detail = _localization.T("Dashboard.LibraryMetric.Detail"),
        Accent = snapshot.LibraryGames > 0 ? "#7FA8D9" : MutedAccent,
        TargetKey = "Library"
    };

    private static readonly string[] LocalizedProperties =
    {
        nameof(Title),
        nameof(Subtitle),
        nameof(RecentActivityTitle),
        nameof(SystemOverviewTitle),
        nameof(SessionStateValue),
        nameof(SessionStateDetail),
        nameof(SessionAutomationText),
        nameof(ProfileMonitorText),
        nameof(LastProfileText),
        nameof(LoggingText),
        nameof(LoggingTitle),
        nameof(LatestBenchmarkTitle),
        nameof(LatestBenchmarkGame),
        nameof(LatestBenchmarkResult),
        nameof(OpenBenchmarksText),
        nameof(BenchmarkEngineBadgeText),
        nameof(HeroNoGamesDetail),
        nameof(OpenLibraryText),
        nameof(ConfigureSessionText),
        nameof(TopProcessesTitle),
        nameof(TopProcessesHint),
        nameof(TopProcessesEmpty),
        nameof(TopProcessesOpenText),
        nameof(OpenLogsText),
        nameof(OpenEngineLogText),
        nameof(OpenActivityLogText),
        nameof(RecentActivityCountText),
        nameof(IsLiveActive),
        nameof(ActivityLiveBadgeText),
        nameof(RunningText),
    };

    private sealed record DashboardSnapshot(
        ActiveSessionState? ActiveSession,
        bool AutoModeEnabled,
        int AutoGames,
        int EnabledProfiles,
        int TotalProfiles,
        int LibraryGames)
    {
        public bool IsSessionActive => ActiveSession?.IsActive == true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _runtime.WatcherStateChanged -= OnRuntimePresentationChanged;
        _runtime.RuntimeStateChanged -= OnRuntimePresentationChanged;
        _runtime.ProfilesChanged -= OnRuntimePresentationChanged;
        _runtime.Activity.CollectionChanged -= OnActivityCollectionChanged;
        _runtime.SessionOptimizationCoordinator.SessionStateChanged -= OnCoordinatorSessionStateChanged;
        if (_ownsSessionBar) SessionBar.Dispose();
    }

    private void OnRuntimePresentationChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        RefreshTexts();
    }

    private void OnActivityCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_disposed) return;
        DispatchIfRequired(RefreshRecentActivity);
    }

    private void RefreshRecentActivity()
    {
        // Activity is newest-first (Insert(0, …)), so Take(3) is the latest three.
        var tail = _runtime.Activity.Take(3).ToList();
        RecentActivity.Clear();
        foreach (var item in tail)
        {
            RecentActivity.Add(item);
        }

        OnPropertyChanged(nameof(RecentActivityCountText));
    }
}
