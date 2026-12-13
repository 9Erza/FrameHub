using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Models.SessionOptimization;
using FrameHub.Core.Services.SessionOptimization;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows.Input;
using System.Windows.Threading;

namespace FrameHub.App.ViewModels;

/// <summary>One line of the dashboard status strip; it opens the page it describes.</summary>
public sealed record DashboardStatusItem(string Text, bool IsOn, string TargetKey);

/// <summary>How many processes one rule holds suspended in the running session.</summary>
public sealed record DashboardSuspendedRule(string Name, int Count);

public sealed class DashboardViewModel : ViewModelBase, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly AppRuntimeService _runtime;
    private readonly SessionOptimizationSettingsService _sessionSettingsService = new();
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
    public string RecentActivityTitle => _localization.T("Dashboard.RecentActivity.Title");

    public DashboardHeroViewModel Hero { get; }
    public DashboardCaptureViewModel Capture { get; internal init; }
    public IReadOnlyList<DashboardStatusItem> StatusItems { get; private set; } = [];
    public IReadOnlyList<DashboardSuspendedRule> SuspendedRules { get; private set; } = [];
    public string SuspendedTitle => _localization.T("Dashboard.Suspended.Title");
    public string SuspendedRuleColumn => _localization.T("Dashboard.Suspended.Rule");
    public string SuspendedCountColumn => _localization.T("Dashboard.Suspended.Processes");
    public string SuspendedNote => _localization.T("Dashboard.Suspended.Note");
    public string FullListText => _localization.T("Dashboard.Suspended.FullList");
    public string OpenText => _localization.T("Dashboard.Benchmark.OpenShort");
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
                RefreshStatusItems(CaptureDashboardSnapshot());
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
    public string TopProcessesEmpty => _localization.T("Dashboard.TopProcesses.Empty");
    public string TopProcessesOpenText => _localization.T("Dashboard.TopProcesses.Open");
    public string OpenLogsText => _localization.T("Dashboard.OpenLogs");
    public string OpenEngineLogText => _localization.T("Dashboard.OpenEngineLog");
    public string OpenShortText => _localization.T("Dashboard.Open");
    public string OpenActivityLogText => _localization.T("Dashboard.OpenActivityLog");
    public bool IsLiveActive => _gamingSession?.IsActive == true;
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

    public DashboardViewModel(LocalizationService localization, AppRuntimeService runtime, SessionBarViewModel? sessionBar = null)
    {
        _localization = localization;
        _runtime = runtime;
        _ownsSessionBar = sessionBar is null;
        SessionBar = sessionBar ?? new SessionBarViewModel(localization, runtime);
        Hero = new DashboardHeroViewModel(localization, runtime, SessionBar, _sessionSettingsService.Load);
        Capture = new DashboardCaptureViewModel(localization);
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
        Hero.Activate();
        _ = SessionBar.RefreshAsync();
        _ = Capture.RefreshAsync();
        _ = RefreshTopProcessesAsync();
    }

    public void DeactivateGamingSection() => Hero.Deactivate();

    private void OnCoordinatorSessionStateChanged(object? sender, ActiveSessionState? session)
    {
        if (_disposed) return;
        DispatchIfRequired(() =>
        {
            if (_disposed) return;
            _gamingSession = session;
            RefreshSessionPresentation();
            OnPropertyChanged(nameof(IsLiveActive));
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
                    Detail = group.InstanceCount > 1
                        ? "×" + group.InstanceCount
                        : string.Format(_localization.UiCulture, _localization.T("Dashboard.TopProcesses.RowDetail"), group.FirstProcessId),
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
        RefreshSessionLists(CaptureDashboardSnapshot());
        Capture.RefreshTexts();

        foreach (string property in LocalizedProperties)
        {
            OnPropertyChanged(property);
        }
    }

    /// <summary>Session state and automation, which change while the dashboard is alive.</summary>
    private void RefreshSessionPresentation() => RefreshSessionLists(CaptureDashboardSnapshot());

    private void RefreshSessionLists(DashboardSnapshot snapshot)
    {
        RefreshStatusItems(snapshot);
        SuspendedRules = (snapshot.ActiveSession?.SuspendedProcesses ?? [])
            .GroupBy(record => (record.RuleId, record.RuleName))
            .Select(rule => new DashboardSuspendedRule(
                SessionDisplayText.RuleName(rule.Key.RuleId, rule.Key.RuleName, _localization), rule.Count()))
            .OrderByDescending(rule => rule.Count)
            .ToList();
        OnPropertyChanged(nameof(SuspendedRules));
    }

    private DashboardSnapshot CaptureDashboardSnapshot()
    {
        SessionOptimizationSettings sessionSettings = _sessionSettingsService.Load();
        return new DashboardSnapshot(
            _runtime.SessionOptimizationCoordinator.ActiveSession,
            sessionSettings.AutoModeEnabled,
            sessionSettings.AutoEnabledGameIds.Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            _runtime.Profiles.Count(p => p.IsEnabled),
            _runtime.Profiles.Count);
    }

    private void RefreshStatusItems(DashboardSnapshot snapshot)
    {
        bool watching = _runtime.IsProfileWatcherActive && snapshot.EnabledProfiles > 0;
        bool automating = snapshot.AutoModeEnabled && snapshot.AutoGames > 0;
        var items = new List<DashboardStatusItem>
        {
            new(watching ? Format("Dashboard.Status.MonitorOn", snapshot.EnabledProfiles, snapshot.TotalProfiles)
                : _localization.T("Dashboard.Status.MonitorOff"), watching, "Profiles"),
            new(automating ? Format("Dashboard.Status.AutomationOn", snapshot.AutoGames)
                : _localization.T("Dashboard.Status.AutomationOff"), automating, "Session"),
            new(BenchmarkEngineBadgeText, IsBenchmarkEngineReady, IsBenchmarkEngineReady ? "Benchmarks" : "Logs")
        };
        if (!string.IsNullOrWhiteSpace(_runtime.LastAppliedProfile))
        {
            items.Add(new(Format("Dashboard.LastProfile.Value", _runtime.LastAppliedProfile), false, "Profiles"));
        }

        StatusItems = items;
        OnPropertyChanged(nameof(StatusItems));
    }

    private string Format(string key, params object[] values) =>
        string.Format(_localization.UiCulture, _localization.T(key), values);

    private static readonly string[] LocalizedProperties =
    {
        nameof(Title),
        nameof(RecentActivityTitle),
        nameof(SuspendedTitle),
        nameof(SuspendedRuleColumn),
        nameof(SuspendedCountColumn),
        nameof(SuspendedNote),
        nameof(FullListText),
        nameof(OpenText),
        nameof(OpenBenchmarksText),
        nameof(BenchmarkEngineBadgeText),
        nameof(HeroNoGamesDetail),
        nameof(OpenLibraryText),
        nameof(ConfigureSessionText),
        nameof(TopProcessesTitle),
        nameof(TopProcessesEmpty),
        nameof(TopProcessesOpenText),
        nameof(OpenLogsText),
        nameof(OpenEngineLogText),
        nameof(OpenShortText),
        nameof(OpenActivityLogText),
        nameof(IsLiveActive),
    };

    private sealed record DashboardSnapshot(
        ActiveSessionState? ActiveSession,
        bool AutoModeEnabled,
        int AutoGames,
        int EnabledProfiles,
        int TotalProfiles);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _runtime.WatcherStateChanged -= OnRuntimePresentationChanged;
        _runtime.RuntimeStateChanged -= OnRuntimePresentationChanged;
        _runtime.ProfilesChanged -= OnRuntimePresentationChanged;
        _runtime.Activity.CollectionChanged -= OnActivityCollectionChanged;
        _runtime.SessionOptimizationCoordinator.SessionStateChanged -= OnCoordinatorSessionStateChanged;
        Hero.Dispose();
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
    }
}
