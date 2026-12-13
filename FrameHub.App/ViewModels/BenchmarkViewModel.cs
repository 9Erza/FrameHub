using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using System.Windows.Threading;
using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.App.ViewModels.Benchmark;
using FrameHub.Core.Logging;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Benchmarking;
using FrameHub.Core.Services.Library;
using FrameHub.Core.Services.SessionOptimization;
using WpfSaveFileDialog = Microsoft.Win32.SaveFileDialog;

namespace FrameHub.App.ViewModels;

public sealed class BenchmarkViewModel : ViewModelBase, IDisposable
{
    public event Action<string>? UserNotificationRequested;
    private readonly LocalizationService _localization;
    private readonly IBenchmarkRuntimeContext _runtime;
    private readonly BenchmarkStorageService _storage;
    private readonly BenchmarkGameDetectionService _detector;
    private readonly Func<IReadOnlyList<LibraryItem>> _libraryProvider;
    private readonly Func<IBenchmarkCaptureBackend> _backendFactory;
    private readonly Func<bool?> _sessionOptimizationProvider;
    private readonly ILogger _logger;
    private readonly Func<(bool Ready, string? Version, string? Error)>? _engineProbe;
    private readonly IBenchmarkCaptureCoordinator _coordinator;
    private readonly DispatcherTimer _detectionTimer;
    private readonly DispatcherTimer _progressTimer;
    private readonly SemaphoreSlim _historyRefreshGate = new(1, 1);
    private readonly Stopwatch _captureClock = new();
    private CancellationTokenSource? _visualResetCts;
    private readonly object _backgroundWorkGate = new();
    private readonly HashSet<Task> _backgroundWork = new();
    private bool _refreshingGames;
    private bool _disposed;
    private string? _preselectedLibraryItemId;
    private BenchmarkGameOptionViewModel? _selectedGame;
    private BenchmarkHistoryItemViewModel? _selectedHistory;
    private BenchmarkHistoryItemViewModel? _comparisonA;
    private BenchmarkHistoryItemViewModel? _comparisonB;
    private BenchmarkResultViewModel? _currentResult;
    private BenchmarkUiState _state;
    private string _statusMessage = string.Empty;
    private string _technicalError = string.Empty;
    private bool _engineReady;
    private string? _engineVersion;
    private int _selectedDuration = 30;
    private int _customDuration = 30;
    private bool _useCustomDuration;
    private int _countdownSeconds = 3;
    private int _remainingCountdown;
    private double _elapsedSeconds;
    private int _selectedTabIndex;

    public BenchmarkComparisonChartViewModel ComparisonChart { get; }

    public ObservableCollection<BenchmarkGameOptionViewModel> Games { get; } = new();
    public ObservableCollection<BenchmarkHistoryItemViewModel> History { get; } = new();
    public ObservableCollection<BenchmarkComparisonRowViewModel> ComparisonRows { get; } = new();
    public ObservableCollection<BenchmarkEnvironmentDifferenceRowViewModel> EnvironmentDifferenceRows { get; } = new();
    private readonly object _comparisonGate = new();

    public ICommand RefreshGamesCommand { get; }
    public ICommand StartCommand { get; }
    public ICommand StopCommand { get; }
    public ICommand RefreshHistoryCommand { get; }
    public ICommand OpenSessionFolderCommand { get; }
    public ICommand DeleteSessionCommand { get; }
    public ICommand ExportComparisonCommand { get; }

    public string Title => _localization.T("Benchmark.Title");
    public string Subtitle => _localization.T("Benchmark.Subtitle");
    public string CaptureTabText => _localization.T("Benchmark.Tab.Capture");
    public string HistoryTabText => _localization.T("Benchmark.Tab.History");
    public string CompareTabText => _localization.T("Benchmark.Tab.Compare");
    public string CaptureEngineStatus => EngineReady ? _localization.T("Benchmark.Capture.EngineReady") : EngineStatus;
    public string CaptureRefreshText => _localization.T("Benchmark.Capture.RefreshGames");
    public string CaptureCustomText => _localization.T("Benchmark.Capture.Custom");
    public string CaptureActiveHint => _localization.T("Benchmark.Capture.ActiveHint");
    public string CaptureHotkeyLabel => _localization.T("Benchmark.Capture.HotkeyLabel");
    public string CaptureHotkeyAlternative => _localization.T("Benchmark.Capture.HotkeyAlternative");
    public string EngineLabel => _localization.T("Benchmark.Engine.Label");
    public string EngineStatus => _engineReady ? _localization.T("Benchmark.Engine.Ready") : _localization.T("Benchmark.Engine.Unavailable");
    public string EngineHint => _engineReady ? _localization.T("Benchmark.Engine.ReadyHint") : _localization.T("Benchmark.Engine.NoService");
    public string SendToCompareText => _localization.T("Benchmark.History.SendToCompare");
    public string ExportNoteText => _localization.T("Benchmark.History.ExportNote");
    public bool CanSendToCompare => SelectedHistory is not null;
    public ICommand SendToCompareCommand { get; }
    public string EngineVersionText => _engineVersion ?? _localization.T("Benchmark.Unavailable");
    public string EmptyGamesText => _localization.T("Benchmark.Games.Empty");
    /// <summary>Hint under the "No running game detected" title (the title already says it).</summary>
    public string NoRunningGameHint => _localization.T("Benchmark.Game.NoneHint");
    public string RunningText => _localization.T("Benchmark.Running");
    public string NotRunningText => _localization.T("Benchmark.NotRunning");
    public string RefreshText => _localization.T("Benchmark.Refresh");
    public string DurationLabel => _localization.T("Benchmark.Duration");
    public string CustomDurationLabel => _localization.T("Benchmark.Duration.Custom");
    public string CountdownLabel => _localization.T("Benchmark.Countdown");
    public string StartText => _localization.T("Benchmark.Start");
    public string StopText => _localization.T("Benchmark.Stop");
    public string ComparableHint => _localization.T("Benchmark.ComparableHint");
    public string ProgressText => string.Format(_localization.T("Benchmark.Progress"), ElapsedSeconds, RequestedDurationSeconds);
    public string StateText => State switch
    {
        // Honest idle copy: never claim readiness while the engine or the
        // target is unavailable. Start stays CanExecute-gated (CanStart).
        BenchmarkUiState.Waiting => string.Format(_localization.T("Benchmark.State.Countdown"), RemainingCountdown),
        BenchmarkUiState.Idle when !EngineReady => _localization.T("Benchmark.Engine.Unavailable"),
        BenchmarkUiState.Idle when HasNoSelectedGame => _localization.T("Benchmark.Game.NoneTitle"),
        BenchmarkUiState.Idle when SelectedGame?.IsRunning != true => _localization.T("Benchmark.NotRunning"),
        _ => _localization.T($"Benchmark.State.{State}"),
    };
    public string HistoryEmptyText => _localization.T("Benchmark.History.Empty");
    public string HistoryEmptyDescription => _localization.T("Benchmark.History.EmptyDescription");
    public string CompareValidationText => BuildCompareValidationText();
    public string CompareMetricHeader => _localization.T("Benchmark.Compare.Column.Metric");
    public string CompareSessionAHeader => _localization.T("Benchmark.Compare.Column.SessionA");
    public string CompareSessionBHeader => _localization.T("Benchmark.Compare.Column.SessionB");
    public string CompareDeltaHeader => _localization.T("Benchmark.Compare.Column.Delta");
    public string CompareChangeHeader => _localization.T("Benchmark.Compare.Column.Change");
    public string EnvironmentDifferencesTitle => _localization.T("Benchmark.Compare.EnvironmentDifferences");
    public string EnvironmentDifferencesHint => _localization.T("Benchmark.Compare.EnvironmentDiffers");
    public bool HasEnvironmentDifferences => EnvironmentDifferenceRows.Count > 0;
    public string OpenFolderText => _localization.T("Benchmark.OpenFolder");
    public string DeleteText => _localization.T("Benchmark.Delete");
    public string ExportComparisonCsvText => _localization.T("Benchmark.Export.ComparisonCsv");
    public string ExportComparisonMarkdownText => _localization.T("Benchmark.Export.ComparisonMarkdown");
    public bool CanExportComparison =>
        ComparisonA is { IsCompleted: true } first && ComparisonB is { IsCompleted: true } second && AreComparable(first, second);

    private static bool AreComparable(BenchmarkHistoryItemViewModel first, BenchmarkHistoryItemViewModel second) =>
        first.Entry.Metadata.SessionId != second.Entry.Metadata.SessionId
        && BenchmarkComparisonService.IsSameGame(first.Entry.Metadata.Game, second.Entry.Metadata.Game);
    public string DiagnosticsText => _localization.T("Benchmark.Diagnostics");
    public string StatusMessage { get => _statusMessage; private set { if (SetProperty(ref _statusMessage, value)) OnPropertyChanged(nameof(PanelStatus)); } }

    private string? _failureCode;
    private BenchmarkNotice.Commands? _noticeCommands;

    public BenchmarkNotice? Notice => _noticeCommands is null ? null : BenchmarkNotice.For(
        _localization,
        new(EngineReady, SelectedGame?.HasMultipleInstances == true, _failureCode, _failureCode is null ? string.Empty : FriendlyError(_failureCode)),
        _noticeCommands);

    /// <summary>The status line of the capture panel, without what the notice above already says.</summary>
    public string PanelStatus => Notice?.Replaces == StatusMessage ? string.Empty : StatusMessage;

    public Action? LogsRequested { get; set; }


    public string TechnicalError { get => _technicalError; private set => SetProperty(ref _technicalError, value); }
    public bool HasGames => Games.Count > 0;
    public bool HasHistory => History.Count > 0;
    public bool HasNoHistory => History.Count == 0;
    public bool HasResult => CurrentResult is not null;
    public bool IsCaptureActive => _coordinator.IsActive || State is BenchmarkUiState.Waiting or BenchmarkUiState.Capturing or BenchmarkUiState.Completing;
    public bool ShowCaptureProgress => IsCaptureActive;
    public bool ShowStartAction => !IsCaptureActive;
    public bool ShowStopAction => IsCaptureActive;
    public string HotkeyStatusText
    {
        get
        {
            BenchmarkHotkeyGesture? gesture = BenchmarkHotkeyGesture.FromSettings(_runtime.Settings.BenchmarkHotkeyEnabled, _runtime.Settings.BenchmarkHotkeyModifiers, _runtime.Settings.BenchmarkHotkeyVirtualKey);
            return string.Format(_localization.T("Benchmark.Hotkey.Status"), gesture?.ToString() ?? _localization.T("Benchmark.Hotkey.NotConfigured"));
        }
    }
    public IReadOnlyList<string> HotkeyTokens
    {
        get
        {
            BenchmarkHotkeyGesture? gesture = BenchmarkHotkeyGesture.FromSettings(_runtime.Settings.BenchmarkHotkeyEnabled, _runtime.Settings.BenchmarkHotkeyModifiers, _runtime.Settings.BenchmarkHotkeyVirtualKey);
            return gesture is null ? [_localization.T("Benchmark.Hotkey.NotConfigured")] : gesture.Value.ToString().Split(" + ", StringSplitOptions.RemoveEmptyEntries);
        }
    }
    public string TestConfigurationTitle => _localization.T("Benchmark.Capture.Configuration");
    public string CurrentStateTitle => _localization.T("Benchmark.Capture.CurrentState");
    public string LatestResultTitle => _localization.T(IsCaptureActive ? "Benchmark.Capture.PreviousResult" : "Benchmark.Capture.LatestResult");
    public string ChangeGameText => _localization.T("Benchmark.Game.Change");
    public string NoRunningGameTitle => _localization.T("Benchmark.Game.NoneTitle");
    public string CustomDurationUnit => _localization.T("Benchmark.Seconds.Short");
    public string CompareEmptyTitle => _localization.T("Benchmark.Compare.EmptyTitle");
    public string CompareEmptyText => _localization.T("Benchmark.Compare.EmptyText");
    public bool HasSelectedGame => SelectedGame is not null;
    public bool HasNoSelectedGame => SelectedGame is null;
    public bool Duration30Selected { get => !UseCustomDuration && SelectedDuration == 30; set { if (value) { UseCustomDuration = false; SelectedDuration = 30; NotifyDurationSelections(); } } }
    public bool Duration60Selected { get => !UseCustomDuration && SelectedDuration == 60; set { if (value) { UseCustomDuration = false; SelectedDuration = 60; NotifyDurationSelections(); } } }
    public bool Duration120Selected { get => !UseCustomDuration && SelectedDuration == 120; set { if (value) { UseCustomDuration = false; SelectedDuration = 120; NotifyDurationSelections(); } } }
    public bool DurationCustomSelected { get => UseCustomDuration; set { if (value) { UseCustomDuration = true; NotifyDurationSelections(); } } }
    public bool Countdown0Selected { get => CountdownSeconds == 0; set { if (value) { CountdownSeconds = 0; NotifyCountdownSelections(); } } }
    public bool Countdown3Selected { get => CountdownSeconds == 3; set { if (value) { CountdownSeconds = 3; NotifyCountdownSelections(); } } }
    public bool Countdown5Selected { get => CountdownSeconds == 5; set { if (value) { CountdownSeconds = 5; NotifyCountdownSelections(); } } }
    public bool HasEnoughComparisonSessions
    {
        get
        {
            List<BenchmarkHistoryItemViewModel> completed = History.Where(item => item.IsCompleted).ToList();
            return completed.SelectMany((left, index) => completed.Skip(index + 1).Select(right => (left, right)))
                .Any(pair => BenchmarkComparisonService.IsSameGame(pair.left.Entry.Metadata.Game, pair.right.Entry.Metadata.Game));
        }
    }
    public bool HasInsufficientComparisonSessions => !HasEnoughComparisonSessions;
    public bool CanStart => !IsCaptureActive && EngineReady && SelectedGame?.IsRunning == true;
    public bool EngineReady { get => _engineReady; private set { if (SetProperty(ref _engineReady, value)) { OnPropertyChanged(nameof(EngineStatus)); OnPropertyChanged(nameof(CaptureEngineStatus)); OnPropertyChanged(nameof(EngineHint)); OnPropertyChanged(nameof(StateText)); OnPropertyChanged(nameof(CanStart)); RaiseCommandStates(); OnPropertyChanged(nameof(Notice)); OnPropertyChanged(nameof(PanelStatus)); } } }
    public int RequestedDurationSeconds => UseCustomDuration ? Math.Clamp(CustomDuration, 10, 600) : SelectedDuration;
    public double ProgressValue => RequestedDurationSeconds <= 0 ? 0 : Math.Clamp(ElapsedSeconds / RequestedDurationSeconds * 100, 0, 100);

    public BenchmarkUiState State
    {
        get => _state;
        private set
        {
            if (!SetProperty(ref _state, value)) return;
            OnPropertyChanged(nameof(StateText)); OnPropertyChanged(nameof(IsCaptureActive)); OnPropertyChanged(nameof(ShowCaptureProgress)); OnPropertyChanged(nameof(ShowStartAction)); OnPropertyChanged(nameof(ShowStopAction)); OnPropertyChanged(nameof(LatestResultTitle)); OnPropertyChanged(nameof(CanStart)); RaiseCommandStates();
        }
    }

    public BenchmarkGameOptionViewModel? SelectedGame
    {
        get => _selectedGame;
        set
        {
            string? previousId = _selectedGame?.Item.Id;
            if (!SetProperty(ref _selectedGame, value)) return;
            _preselectedLibraryItemId = value?.Item.Id;
            StatusMessage = value?.HasMultipleInstances == true ? _localization.T("Benchmark.Error.MultipleInstances") : string.Empty;
            _failureCode = null;
            OnPropertyChanged(nameof(Notice)); OnPropertyChanged(nameof(PanelStatus));
            OnPropertyChanged(nameof(StateText)); OnPropertyChanged(nameof(CanStart)); OnPropertyChanged(nameof(HasSelectedGame)); OnPropertyChanged(nameof(HasNoSelectedGame)); RaiseCommandStates();
            if (value is not null && !string.Equals(previousId, value.Item.Id, StringComparison.OrdinalIgnoreCase))
                _runtime.AddActivity(string.Format(_localization.T("Benchmark.Log.TargetSelected"), value.DisplayName));
        }
    }

    public BenchmarkHistoryItemViewModel? SelectedHistory
    {
        get => _selectedHistory;
        set
        {
            if (SetProperty(ref _selectedHistory, value))
            {
                if (value is not null) _ = TrackBackgroundWork(ShowHistoryResultAsync(value));
                OnPropertyChanged(nameof(CanSendToCompare));
                System.Windows.Input.CommandManager.InvalidateRequerySuggested();
            }
        }
    }
    public BenchmarkHistoryItemViewModel? ComparisonA { get => _comparisonA; set { if (SetProperty(ref _comparisonA, value)) RebuildComparison(); } }
    public BenchmarkHistoryItemViewModel? ComparisonB { get => _comparisonB; set { if (SetProperty(ref _comparisonB, value)) RebuildComparison(); } }
    public BenchmarkResultViewModel? CurrentResult { get => _currentResult; private set { if (SetProperty(ref _currentResult, value)) OnPropertyChanged(nameof(HasResult)); } }
    public int SelectedDuration { get => _selectedDuration; set { if (SetProperty(ref _selectedDuration, value)) { DurationChanged(); NotifyDurationSelections(); } } }
    public int CustomDuration { get => _customDuration; set { if (SetProperty(ref _customDuration, Math.Clamp(value, 10, 600))) DurationChanged(); } }
    public bool UseCustomDuration { get => _useCustomDuration; set { if (SetProperty(ref _useCustomDuration, value)) { DurationChanged(); NotifyDurationSelections(); } } }
    public int CountdownSeconds { get => _countdownSeconds; set { if (SetProperty(ref _countdownSeconds, value)) NotifyCountdownSelections(); } }
    public int RemainingCountdown { get => _remainingCountdown; private set { if (SetProperty(ref _remainingCountdown, value)) OnPropertyChanged(nameof(StateText)); } }
    public double ElapsedSeconds { get => _elapsedSeconds; private set { if (SetProperty(ref _elapsedSeconds, value)) { OnPropertyChanged(nameof(ProgressValue)); OnPropertyChanged(nameof(ProgressText)); } } }
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (SetProperty(ref _selectedTabIndex, value)) UpdateComparisonChart();
        }
    }

    public BenchmarkViewModel(
        LocalizationService localization,
        IBenchmarkRuntimeContext runtime,
        BenchmarkStorageService? storage = null,
        BenchmarkGameDetectionService? detector = null,
        Func<IReadOnlyList<LibraryItem>>? libraryProvider = null,
        Func<IBenchmarkCaptureBackend>? backendFactory = null,
        Func<bool?>? sessionOptimizationProvider = null,
        ILogger? logger = null,
        Func<(bool Ready, string? Version, string? Error)>? engineProbe = null,
        IBenchmarkCaptureCoordinator? coordinator = null)
    {
        _localization = localization;
        _runtime = runtime;
        _storage = storage ?? new BenchmarkStorageService();
        _detector = detector ?? new BenchmarkGameDetectionService(
            new SystemBenchmarkProcessSnapshotProvider(runtime.ProcessObservationProvider));
        _libraryProvider = libraryProvider ?? (() => new LibraryService().LoadItems());
        _backendFactory = backendFactory ?? (() => new PresentMonApiCaptureBackend(storage: _storage));
        _sessionOptimizationProvider = sessionOptimizationProvider ?? (() => new SessionStateService().Load()?.IsActive);
        _logger = logger ?? LoggerService.Instance;
        ComparisonChart = new BenchmarkComparisonChartViewModel(_storage, localization, _logger);
        _engineProbe = engineProbe;
        _coordinator = coordinator ?? (backendFactory != null || storage != null ? new BenchmarkCaptureCoordinator(_storage, _backendFactory) : (runtime.BenchmarkCoordinator ?? new BenchmarkCaptureCoordinator(_storage, _backendFactory)));
        _coordinator.StateChanged += OnCoordinatorStateChanged;

        _detectionTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _detectionTimer.Tick += async (_, _) => { if (!IsCaptureActive) await RefreshGamesAsync(); };
        _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _progressTimer.Tick += (_, _) => ElapsedSeconds = _captureClock.Elapsed.TotalSeconds;

        RefreshGamesCommand = new AsyncRelayCommand(_ => RefreshGamesAsync(), _ => !IsCaptureActive);
        StartCommand = new AsyncRelayCommand(_ => RunTrackedCaptureAsync(), _ => CanStart);
        StopCommand = new RelayCommand(_ => Stop(), _ => IsCaptureActive);
        RefreshHistoryCommand = new AsyncRelayCommand(_ => RefreshHistoryAsync());
        OpenSessionFolderCommand = new RelayCommand(OpenSessionFolder, parameter => ResolveEntry(parameter) is not null);
        DeleteSessionCommand = new RelayCommand(DeleteSession, parameter => ResolveEntry(parameter) is not null);
        ExportComparisonCommand = new RelayCommand(ExportComparison, _ => CanExportComparison);
        SendToCompareCommand = new RelayCommand(_ => SendToCompare(), _ => CanSendToCompare);

        _noticeCommands = new(
            new RelayCommand(_ => ProbeEngine()), new RelayCommand(_ => LogsRequested?.Invoke()), StartCommand, RefreshGamesCommand);
        State = BenchmarkUiState.Idle;
        ProbeEngine();
        _ = TrackBackgroundWork(RefreshHistoryAsync());
    }

    private bool _isLocallyAwaitingCapture;
    private bool _localTerminalApplied;

    private void OnCoordinatorStateChanged(object? sender, BenchmarkCaptureStateSnapshot snapshot) =>
        DispatchIfRequired(() => ApplyCoordinatorSnapshot(snapshot));

    private void ApplyCoordinatorSnapshot(BenchmarkCaptureStateSnapshot snapshot)
    {
        if (_disposed || IsStaleSnapshot(snapshot)) return;

        if (snapshot.State is CoordinatorState.Completed or CoordinatorState.Cancelled or CoordinatorState.Failed)
            ApplyTerminalSnapshot(snapshot);
        else
            ApplyRunningSnapshot(snapshot);

        RaiseCommandStates();
    }

    private void ApplyRunningSnapshot(BenchmarkCaptureStateSnapshot snapshot)
    {
        switch (snapshot.State)
        {
            case CoordinatorState.Waiting:
                RemainingCountdown = snapshot.RemainingCountdownSeconds;
                State = BenchmarkUiState.Waiting;
                break;
            case CoordinatorState.Capturing:
                State = BenchmarkUiState.Capturing;
                _captureClock.Restart();
                _progressTimer.Start();
                break;
            case CoordinatorState.Completing:
                State = BenchmarkUiState.Completing;
                StopProgress();
                break;
            case CoordinatorState.Stopping:
                StopProgress();
                break;
            case CoordinatorState.Idle:
                StopProgress();
                if (!_isLocallyAwaitingCapture && State != BenchmarkUiState.Idle) State = BenchmarkUiState.Idle;
                break;
        }
    }

    private void ApplyTerminalSnapshot(BenchmarkCaptureStateSnapshot snapshot)
    {
        StopProgress();
        // A locally awaited capture applies its own terminal state from the outcome.
        if (!_isLocallyAwaitingCapture) ApplyRemoteTerminalState(snapshot);
    }

    /// <summary>
    /// A locally awaited capture owns its terminal transition through the StartCaptureAsync outcome.
    /// Coordinator notifications drain asynchronously on the ThreadPool, so a stale non-terminal
    /// snapshot can arrive after that outcome (or after the coordinator became inactive) and must not
    /// overwrite it. In-order snapshots of the running capture are still applied.
    /// </summary>
    private bool IsStaleSnapshot(BenchmarkCaptureStateSnapshot snapshot) =>
        (_isLocallyAwaitingCapture && _localTerminalApplied) || (snapshot.IsActive && !_coordinator.IsActive);

    /// <summary>Terminal state of a capture this view model did not start itself.</summary>
    private void ApplyRemoteTerminalState(BenchmarkCaptureStateSnapshot snapshot)
    {
        BenchmarkUiState terminal = snapshot.State switch
        {
            CoordinatorState.Completed => BenchmarkUiState.Completed,
            CoordinatorState.Cancelled => BenchmarkUiState.Cancelled,
            _ => BenchmarkUiState.Failed
        };

        if (terminal == BenchmarkUiState.Completed) ElapsedSeconds = SecondsSinceStart(snapshot);

        State = terminal;
        if (terminal == BenchmarkUiState.Failed)
        {
            string code = snapshot.ErrorCode ?? "capture_failed";
            _failureCode = code;
            StatusMessage = FriendlyError(code);
            OnPropertyChanged(nameof(Notice));
            TechnicalError = $"[{code}]";
        }
        else
        {
            StatusMessage = _localization.T($"Benchmark.Message.{terminal}");
        }

        _ = TrackBackgroundWork(RefreshHistoryAsync());
        _ = ResetTerminalStateAsync(terminal);
    }

    private double SecondsSinceStart(BenchmarkCaptureStateSnapshot snapshot) =>
        snapshot.CaptureStartedAtUtc is { } startedAt
            ? Math.Max(0, (DateTimeOffset.UtcNow - startedAt).TotalSeconds)
            : _captureClock.Elapsed.TotalSeconds;

    private void StopProgress()
    {
        _captureClock.Stop();
        _progressTimer.Stop();
    }

    private static void DispatchIfRequired(Action action) => UiThreadDispatch.Post(action);

    public void Activate()
    {
        if (_disposed) return;
        _detectionTimer.Start();
        UpdateComparisonChart();
        _ = RefreshGamesAsync();
    }

    public void Deactivate()
    {
        _detectionTimer.Stop();
        UpdateComparisonChart();
    }

    public void Preselect(LibraryItem item)
    {
        _preselectedLibraryItemId = item.Id;
        SelectedTabIndex = 0;
        BenchmarkGameOptionViewModel? existing = Games.FirstOrDefault(game => game.Item.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase));
        if (existing is not null) SelectedGame = existing;
        _ = RefreshGamesAsync();
    }

    private bool IsGameRefreshBlocked => _refreshingGames || _disposed || IsCaptureActive;

    public async Task RefreshGamesAsync()
    {
        if (IsGameRefreshBlocked) return;
        _refreshingGames = true;
        try
        {
            (IReadOnlyList<LibraryItem> items, IReadOnlyList<BenchmarkRunningGame> running) = await Task.Run(() =>
            {
                IReadOnlyList<LibraryItem> loaded = _libraryProvider();
                return (loaded, _detector.Detect(loaded));
            });
            ShowGames(items, running);
        }
        catch (Exception ex)
        {
            StatusMessage = _localization.T("Benchmark.Error.Detection");
            TechnicalError = ex.ToString();
            _logger.Warn($"Benchmark game detection failed: {ex.Message}");
        }
        finally { _refreshingGames = false; }
    }

    private void ShowGames(IReadOnlyList<LibraryItem> items, IReadOnlyList<BenchmarkRunningGame> running)
    {
        string? selectedId = _preselectedLibraryItemId ?? SelectedGame?.Item.Id;
        Games.Clear();
        foreach (LibraryItem item in items.Where(IsBenchmarkable).OrderBy(item => item.DisplayName))
        {
            Games.Add(CreateGameOption(item, running));
        }

        List<BenchmarkGameOptionViewModel> runningOptions = Games.Where(game => game.IsRunning).ToList();
        SelectedGame = FindGame(selectedId)
            ?? (runningOptions.Count == 1 ? runningOptions[0] : FindGame(SelectedGame?.Item.Id));
        OnPropertyChanged(nameof(HasGames));
        if (Games.Count == 0 || runningOptions.Count == 0) StatusMessage = EmptyGamesText;
    }

    private static bool IsBenchmarkable(LibraryItem item) =>
        item.Type == LibraryItemType.Game && item.IsEnabled && item.AllowBenchmark;

    private BenchmarkGameOptionViewModel? FindGame(string? libraryItemId) =>
        Games.FirstOrDefault(game => game.Item.Id.Equals(libraryItemId, StringComparison.OrdinalIgnoreCase));

    private BenchmarkGameOptionViewModel CreateGameOption(LibraryItem item, IReadOnlyList<BenchmarkRunningGame> running)
    {
        List<BenchmarkRunningGame> matches = running.Where(match => match.LibraryItem.Id.Equals(item.Id, StringComparison.OrdinalIgnoreCase)).ToList();
        return new BenchmarkGameOptionViewModel
        {
            Item = item,
            RunningGame = matches.Count == 1 ? matches[0] : null,
            HasMultipleInstances = matches.Count > 1,
            SourceText = _localization.T($"Benchmark.Source.{item.Source}"),
            StatusText = RunningStatusText(matches.Count)
        };
    }

    private string RunningStatusText(int instances) => instances switch
    {
        0 => NotRunningText,
        1 => RunningText,
        _ => _localization.T("Benchmark.Error.MultipleInstances")
    };

    public Task StartAsync() => PrepareAndStartCaptureAsync(CountdownSeconds, notify: false);

    private async Task PrepareAndStartCaptureAsync(int effectiveCountdownSeconds, bool notify)
    {
        if (!CanStart || SelectedGame?.RunningGame is not BenchmarkRunningGame running) return;

        _visualResetCts?.Cancel();
        TechnicalError = string.Empty;
        _failureCode = null;
        OnPropertyChanged(nameof(Notice)); OnPropertyChanged(nameof(PanelStatus));
        ElapsedSeconds = 0;

        BenchmarkCaptureRequest request = CreateCaptureRequest(running, effectiveCountdownSeconds);
        string gameName = running.LibraryItem.DisplayName;

        _runtime.AddActivity(string.Format(_localization.T("Benchmark.Log.Started"), gameName, RequestedDurationSeconds));
        if (notify) UserNotificationRequested?.Invoke(string.Format(_localization.T("Benchmark.Hotkey.Started"), gameName));

        _isLocallyAwaitingCapture = true;
        _localTerminalApplied = false;
        try
        {
            _captureClock.Restart();
            _progressTimer.Start();

            BenchmarkCaptureOutcome outcome = await _coordinator.StartCaptureAsync(request);

            StopProgress();
            await ApplyCaptureOutcomeAsync(outcome, gameName, notify);
        }
        finally
        {
            _isLocallyAwaitingCapture = false;
            RaiseCommandStates();
        }
    }

    private BenchmarkCaptureRequest CreateCaptureRequest(BenchmarkRunningGame running, int countdownSeconds)
    {
        ProcessProfile? profile = FindActiveProfile(running.LibraryItem);
        return new BenchmarkCaptureRequest
        {
            Target = running.Target,
            Process = running.Process,
            AppVersion = new AppInfo().Version,
            ProfileId = profile?.Id,
            ProfileName = profile?.DisplayName,
            SessionOptimizationActive = _sessionOptimizationProvider(),
            DurationSeconds = RequestedDurationSeconds,
            CountdownSeconds = countdownSeconds
        };
    }

    private Task ApplyCaptureOutcomeAsync(BenchmarkCaptureOutcome outcome, string gameName, bool notify)
    {
        switch (outcome.Status)
        {
            case CoordinatorStatus.Completed:
                return ApplyCompletedOutcomeAsync(outcome, gameName, notify);
            case CoordinatorStatus.Cancelled:
                return ApplyCancelledOutcomeAsync();
            case CoordinatorStatus.Failed:
                return ApplyFailedOutcomeAsync(outcome, notify);
            case CoordinatorStatus.AlreadyRunning:
                _logger.Warn("StartCaptureAsync ignored because benchmark capture is already running.");
                return Task.CompletedTask;
            default:
                return Task.CompletedTask;
        }
    }

    private async Task ApplyCompletedOutcomeAsync(BenchmarkCaptureOutcome outcome, string gameName, bool notify)
    {
        ElapsedSeconds = outcome.Result?.Session.Metadata.CaptureDurationSeconds ?? _captureClock.Elapsed.TotalSeconds;
        await RefreshHistoryAsync();
        await ShowCapturedSessionAsync(outcome.Result?.Session.Metadata.SessionId);
        State = BenchmarkUiState.Completed;
        StatusMessage = _localization.T("Benchmark.Message.Completed");
        _localTerminalApplied = true;
        _runtime.AddActivity(string.Format(_localization.T("Benchmark.Log.Completed"), gameName));
        if (notify) UserNotificationRequested?.Invoke(_localization.T("Benchmark.Hotkey.Completed"));
        _ = ResetTerminalStateAsync(BenchmarkUiState.Completed);
    }

    private async Task ShowCapturedSessionAsync(Guid? sessionId)
    {
        BenchmarkHistoryItemViewModel? completed = History.FirstOrDefault(item => item.Entry.Metadata.SessionId == sessionId);
        if (completed is not null) await ShowHistoryResultAsync(completed);
    }

    private async Task ApplyCancelledOutcomeAsync()
    {
        State = BenchmarkUiState.Cancelled;
        StatusMessage = _localization.T("Benchmark.Message.Cancelled");
        _localTerminalApplied = true;
        _runtime.AddActivity(_localization.T("Benchmark.Log.Cancelled"), "Warn");
        await RefreshHistoryAsync();
        _ = ResetTerminalStateAsync(BenchmarkUiState.Cancelled);
    }

    private async Task ApplyFailedOutcomeAsync(BenchmarkCaptureOutcome outcome, bool notify)
    {
        State = BenchmarkUiState.Failed;
        _localTerminalApplied = true;
        string code = outcome.ErrorCode ?? "capture_failed";
        _failureCode = code;
        StatusMessage = FriendlyError(code);
        OnPropertyChanged(nameof(Notice));
        TechnicalError = string.IsNullOrWhiteSpace(outcome.TechnicalDetail) ? $"[{code}]" : $"[{code}] {outcome.TechnicalDetail}";
        _logger.Error($"Benchmark capture failed [{code}].");
        _runtime.AddActivity(string.Format(_localization.T("Benchmark.Log.Failed"), code), "Error");
        await RefreshHistoryAsync();
        if (notify) UserNotificationRequested?.Invoke(_localization.T("Benchmark.Hotkey.CouldNotStart"));
        _ = ResetTerminalStateAsync(BenchmarkUiState.Failed);
    }

    public void Stop() => _ = _coordinator.StopAsync();

    private Task RunTrackedCaptureAsync() => StartAsync();

    public async Task HandleGlobalHotkeyAsync()
    {
        if (IsCaptureActive || _coordinator.IsActive)
        {
            await _coordinator.StopAsync();
            _runtime.AddActivity(_localization.T("Benchmark.Log.HotkeyStop"), "Warn");
            UserNotificationRequested?.Invoke(_localization.T("Benchmark.Hotkey.Stopped"));
            return;
        }

        await RefreshGamesAsync();
        BenchmarkGameOptionViewModel? target = SelectedGame?.IsRunning == true ? SelectedGame : null;
        if (target is null)
        {
            List<BenchmarkGameOptionViewModel> running = Games.Where(game => game.IsRunning).ToList();
            if (running.Count == 1) target = running[0];
            else
            {
                string message = running.Count > 1 ? _localization.T("Benchmark.Hotkey.Ambiguous") : _localization.T("Benchmark.Hotkey.NoGame");
                StatusMessage = message;
                _runtime.AddActivity(message, "Warn");
                UserNotificationRequested?.Invoke(_localization.T("Benchmark.Hotkey.CouldNotStart"));
                return;
            }
        }

        SelectedGame = target;
        await PrepareAndStartCaptureAsync(0, notify: true);
    }

    private async Task ResetTerminalStateAsync(BenchmarkUiState terminalState)
    {
        _visualResetCts?.Cancel();
        _visualResetCts = new CancellationTokenSource();
        var token = _visualResetCts.Token;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(2), token);
            if (!_disposed && State == terminalState) State = BenchmarkUiState.Idle;
        }
        catch (OperationCanceledException)
        {
            // Visual reset canceled
        }
    }

    public async Task CancelAndWaitForCleanupAsync(CancellationToken cancellationToken = default)
    {
        await _coordinator.StopAsync(cancellationToken);
    }

    public async Task RefreshHistoryAsync()
    {
        await _historyRefreshGate.WaitAsync();
        try
        {
            BenchmarkHistoryResult result = await Task.Run(_storage.EnumerateSessions);
            Guid? selectedId = SelectedHistory?.Entry.Metadata.SessionId;
            History.Clear();
            foreach (BenchmarkHistoryEntry entry in result.Sessions) History.Add(new BenchmarkHistoryItemViewModel(entry, _localization));
            SelectedHistory = History.FirstOrDefault(item => item.Entry.Metadata.SessionId == selectedId && item.IsCompleted)
                ?? History.FirstOrDefault(item => item.IsCompleted);
            OnPropertyChanged(nameof(HasHistory));
            OnPropertyChanged(nameof(HasNoHistory));
            OnPropertyChanged(nameof(HasEnoughComparisonSessions));
            OnPropertyChanged(nameof(HasInsufficientComparisonSessions));
            RebuildComparison();
        }
        catch (Exception ex)
        {
            StatusMessage = _localization.T("Benchmark.Error.History");
            TechnicalError = ex.ToString();
            _logger.Warn($"Benchmark history refresh failed: {ex.Message}");
        }
        finally
        {
            _historyRefreshGate.Release();
        }
    }

    public void RefreshTexts()
    {
        ComparisonChart.RefreshTexts();
        Guid? selectedId = SelectedHistory?.Entry.Metadata.SessionId;
        Guid? comparisonAId = ComparisonA?.Entry.Metadata.SessionId;
        Guid? comparisonBId = ComparisonB?.Entry.Metadata.SessionId;
        IReadOnlyList<BenchmarkHistoryEntry> entries = History.Select(item => item.Entry).ToList();
        History.Clear();
        foreach (BenchmarkHistoryEntry entry in entries) History.Add(new BenchmarkHistoryItemViewModel(entry, _localization));
        SelectedHistory = History.FirstOrDefault(item => item.Entry.Metadata.SessionId == selectedId);
        ComparisonA = History.FirstOrDefault(item => item.Entry.Metadata.SessionId == comparisonAId);
        ComparisonB = History.FirstOrDefault(item => item.Entry.Metadata.SessionId == comparisonBId);
        OnPropertyChanged(string.Empty);
        if (CurrentResult is not null) CurrentResult = new BenchmarkResultViewModel(CurrentResult.Entry, CurrentResult.ChartPoints, _localization);
        RebuildComparison();
    }

    private async Task ShowHistoryResultAsync(BenchmarkHistoryItemViewModel item)
    {
        if (!item.IsCompleted) { CurrentResult = null; StatusMessage = item.Entry.Metadata.DiagnosticMessage ?? item.Entry.ReadError ?? item.StatusText; return; }
        try
        {
            IReadOnlyList<BenchmarkChartPoint> points = await Task.Run(() =>
            {
                IReadOnlyList<BenchmarkFrameSample> frames = _storage.LoadRawFrames(item.Entry.SessionDirectory);
                return BenchmarkChartData.BuildPresentedSeries(frames, item.Entry.Metadata.Process.ProcessId, item.Entry.Summary?.SelectedSwapChainAddress);
            });
            CurrentResult = new BenchmarkResultViewModel(item.Entry, points, _localization);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            CurrentResult = new BenchmarkResultViewModel(item.Entry, Array.Empty<BenchmarkChartPoint>(), _localization);
            StatusMessage = _localization.T("Benchmark.Error.RawData");
            TechnicalError = ex.ToString();
            _logger.Warn($"Benchmark raw data could not be loaded from '{item.Entry.SessionDirectory}': {ex.Message}");
        }
    }

    private void UpdateComparisonChart() => DispatchIfRequired(() =>
    {
        if (_disposed) return;
        bool isComparisonVisible = SelectedTabIndex == 2 && _detectionTimer.IsEnabled;
        if (isComparisonVisible && CanExportComparison)
        {
            _ = TrackBackgroundWork(ComparisonChart.LoadAsync(ComparisonA!.Entry, ComparisonB!.Entry));
            return;
        }

        ComparisonChart.Clear();
    });

    private void RebuildComparison()
    {
        UpdateComparisonChart();
        // ComparisonRows/EnvironmentDifferenceRows are rebuilt from the UI/test thread
        // (ComparisonA/B setters) and from ThreadPool history refreshes
        // (RefreshHistoryAsync fire-and-forget). ObservableCollection is not thread-safe:
        // concurrent Clear/Add corrupted the list and threw ArgumentOutOfRangeException
        // out of List.Insert. Serialize whole rebuilds through one gate.
        lock (_comparisonGate)
        {
            ComparisonRows.Clear();
            EnvironmentDifferenceRows.Clear();
            OnPropertyChanged(nameof(CompareValidationText));
            OnPropertyChanged(nameof(ShowCompareNotice));
            OnPropertyChanged(nameof(HasEnvironmentDifferences));
            if (!CanExportComparison) return;
            foreach (BenchmarkComparisonMetric metric in BenchmarkComparisonService.Compare(ComparisonA!.Entry, ComparisonB!.Entry))
            {
                ComparisonRows.Add(new BenchmarkComparisonRowViewModel(metric, _localization.T($"Benchmark.Metric.{metric.Key}"), _localization.CurrentLanguage));
            }

            foreach (BenchmarkEnvironmentDifference difference in BenchmarkComparisonService.CompareEnvironments(ComparisonA.Entry, ComparisonB.Entry))
            {
                EnvironmentDifferenceRows.Add(new BenchmarkEnvironmentDifferenceRowViewModel(
                    EnvironmentDifferenceLabel(difference.Key),
                    difference.FirstValue,
                    difference.SecondValue));
            }

            OnPropertyChanged(nameof(HasEnvironmentDifferences));
        }

        OnPropertyChanged(nameof(CanExportComparison));
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private static readonly Dictionary<string, string> EnvironmentLabelKeys = new()
    {
        [BenchmarkComparisonService.EnvironmentKeyOs] = "Benchmark.Environment.Os",
        [BenchmarkComparisonService.EnvironmentKeyCpu] = "Benchmark.Environment.Cpu",
        [BenchmarkComparisonService.EnvironmentKeyGpu] = "Benchmark.Environment.Gpu",
        [BenchmarkComparisonService.EnvironmentKeyGpuDriver] = "Benchmark.Environment.GpuDriver",
        [BenchmarkComparisonService.EnvironmentKeyMemory] = "Benchmark.Environment.Memory",
        [BenchmarkComparisonService.EnvironmentKeyDisplayResolution] = "Benchmark.Environment.Display",
        [BenchmarkComparisonService.EnvironmentKeyDisplayRefreshRate] = "Benchmark.Environment.RefreshRate",
        [BenchmarkComparisonService.EnvironmentKeyFrameHubVersion] = "Benchmark.Environment.FrameHub"
    };

    private string EnvironmentDifferenceLabel(string key) =>
        EnvironmentLabelKeys.TryGetValue(key, out string? labelKey) ? _localization.T(labelKey) : key;

    /// <summary>A comparison that is simply ready needs no sentence; anything else does.</summary>
    public bool ShowCompareNotice => CompareValidationText != _localization.T("Benchmark.Compare.Ready");

    string BuildCompareValidationText()
    {
        if (ComparisonA is null || ComparisonB is null) return _localization.T("Benchmark.Compare.SelectTwo");
        if (!ComparisonA.IsCompleted || !ComparisonB.IsCompleted) return _localization.T("Benchmark.Compare.CompletedOnly");
        if (ComparisonA.Entry.Metadata.SessionId == ComparisonB.Entry.Metadata.SessionId) return _localization.T("Benchmark.Compare.SameSession");
        return BenchmarkComparisonService.IsSameGame(ComparisonA.Entry.Metadata.Game, ComparisonB.Entry.Metadata.Game)
            ? _localization.T("Benchmark.Compare.Ready")
            : _localization.T("Benchmark.Compare.DifferentGames");
    }

    private ProcessProfile? FindActiveProfile(LibraryItem item) => _runtime.Profiles.FirstOrDefault(profile => profile.IsEnabled
        && string.Equals(ProfileService.NormalizeProcessName(profile.ProcessName), ProfileService.NormalizeProcessName(_runtime.LastAppliedProfile), StringComparison.OrdinalIgnoreCase)
        && (profile.LibraryItemId?.Equals(item.Id, StringComparison.OrdinalIgnoreCase) == true || ProfileService.MatchesIdentity(profile, item.ProcessName, item.ExecutablePath)));

    private void ProbeEngine()
    {
        if (_engineProbe is not null)
        {
            (bool ready, string? version, string? error) = _engineProbe();
            EngineReady = ready;
            _engineVersion = version;
            TechnicalError = error ?? string.Empty;
            OnPropertyChanged(nameof(EngineVersionText));
            return;
        }
        try
        {
            string path = new PresentMonApiDllLocator().Locate();
            EngineReady = true;
            _engineVersion = FileVersionInfo.GetVersionInfo(path).FileVersion;
            OnPropertyChanged(nameof(EngineVersionText));
        }
        catch (Exception ex)
        {
            EngineReady = false;
            TechnicalError = ex.Message;
            _logger.Warn($"PresentMon benchmark engine unavailable: {ex.Message}");
        }
    }

    private string FriendlyError(string code) => code switch
    {
        "presentmon_unavailable" or "presentmon_api_status" => _localization.T("Benchmark.Error.EngineUnavailable"),
        "target_disappeared" or "target_not_running" => _localization.T("Benchmark.Error.GameExited"),
        "target_identity_changed" => _localization.T("Benchmark.Error.IdentityChanged"),
        "target_path_mismatch" or "missing_library_identity" => _localization.T("Benchmark.Error.Target"),
        "zero_usable_frames" => _localization.T("Benchmark.Error.ZeroFrames"),
        _ => _localization.T("Benchmark.Error.Capture")
    };

    private void OpenSessionFolder(object? parameter)
    {
        BenchmarkHistoryEntry? entry = ResolveEntry(parameter);
        if (entry is null) return;
        try { Process.Start(new ProcessStartInfo { FileName = _storage.ValidateSessionDirectory(entry.SessionDirectory), UseShellExecute = true }); }
        catch (Exception ex) { StatusMessage = _localization.T("Benchmark.Error.OpenFolder"); TechnicalError = ex.ToString(); }
    }

    private void DeleteSession(object? parameter)
    {
        BenchmarkHistoryEntry? entry = ResolveEntry(parameter);
        if (entry is null) return;
        bool confirmed = ModernDialogService.ShowConfirm(
            System.Windows.Application.Current?.MainWindow,
            _localization.T("Benchmark.Delete.Title"),
            _localization.T("Benchmark.Delete.Confirm"),
            DeleteText,
            _localization.T("Dialog.Cancel"));
        if (!confirmed) return;
        try
        {
            _storage.DeleteSession(entry.SessionDirectory);
            _runtime.AddActivity(string.Format(_localization.T("Benchmark.Log.Deleted"), entry.Metadata.Game.DisplayName));
            _ = TrackBackgroundWork(RefreshHistoryAsync());
        }
        catch (Exception ex) { StatusMessage = _localization.T("Benchmark.Error.Delete"); TechnicalError = ex.ToString(); _logger.Error("Benchmark session delete failed.", ex); }
    }

    private void SendToCompare()
    {
        if (SelectedHistory is null) return;
        ComparisonA = SelectedHistory;
        if (ComparisonB is null || Equals(ComparisonB, ComparisonA))
        {
            ComparisonB = History.FirstOrDefault(item => !Equals(item, ComparisonA));
        }

        SelectedTabIndex = 2;
    }

    private void ExportComparison(object? parameter)
    {
        if (ComparisonA?.Entry is not { } first || ComparisonB?.Entry is not { } second) return;
        bool markdown = string.Equals(parameter as string, "md", StringComparison.OrdinalIgnoreCase);
        var format = markdown
            ? BenchmarkComparisonExportService.ReportFormat.Markdown
            : BenchmarkComparisonExportService.ReportFormat.Csv;
        string extension = markdown ? "md" : "csv";
        try
        {
            string report = BenchmarkComparisonExportService.Export(first, second, format);
            if (PickExportPath(markdown, extension) is not { } path) return;
            File.WriteAllText(path, report, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            StatusMessage = string.Format(_localization.T("Benchmark.Export.Saved"), path);
            _runtime.AddActivity(StatusMessage);
        }
        catch (Exception ex) { StatusMessage = _localization.T("Benchmark.Error.Export"); TechnicalError = ex.ToString(); _logger.Warn($"Comparison export failed: {ex.Message}"); }
    }

    private static string? PickExportPath(bool markdown, string extension)
    {
        var dialog = new WpfSaveFileDialog
        {
            Filter = markdown ? "Markdown (*.md)|*.md" : "CSV (*.csv)|*.csv",
            DefaultExt = extension,
            FileName = $"framehub-comparison-{DateTime.Now:yyyyMMdd-HHmmss}.{extension}",
            OverwritePrompt = true,
            AddExtension = true
        };
        // Owned by the main window so the prompt cannot hide behind it; ownerless only in headless tests.
        System.Windows.Window? owner = System.Windows.Application.Current?.MainWindow;
        bool? picked = owner != null ? dialog.ShowDialog(owner) : dialog.ShowDialog();
        return picked == true ? dialog.FileName : null;
    }

    private static BenchmarkHistoryEntry? ResolveEntry(object? parameter) => parameter switch
    {
        BenchmarkHistoryItemViewModel item => item.Entry,
        BenchmarkResultViewModel result => result.Entry,
        _ => null
    };

    private void DurationChanged()
    {
        OnPropertyChanged(nameof(RequestedDurationSeconds)); OnPropertyChanged(nameof(ProgressValue)); OnPropertyChanged(nameof(ProgressText));
    }

    public void RefreshHotkeyStatus() { OnPropertyChanged(nameof(HotkeyStatusText)); OnPropertyChanged(nameof(HotkeyTokens)); }

    private void NotifyDurationSelections()
    {
        OnPropertyChanged(nameof(Duration30Selected)); OnPropertyChanged(nameof(Duration60Selected));
        OnPropertyChanged(nameof(Duration120Selected)); OnPropertyChanged(nameof(DurationCustomSelected));
    }

    private void NotifyCountdownSelections()
    {
        OnPropertyChanged(nameof(Countdown0Selected)); OnPropertyChanged(nameof(Countdown3Selected)); OnPropertyChanged(nameof(Countdown5Selected));
    }

    private void RaiseCommandStates()
    {
        (StartCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        ComparisonChart.Clear();
        _visualResetCts?.Cancel();
        _visualResetCts?.Dispose();
        _coordinator.StateChanged -= OnCoordinatorStateChanged;
        _detectionTimer.Stop(); _progressTimer.Stop();
    }

    /// <summary>
    /// Registers a fire-and-forget background operation that touches benchmark
    /// store files (history refresh, history-result load) so callers can drain
    /// it deterministically through <see cref="WaitForBackgroundWorkAsync"/>.
    /// Only file-bearing work is tracked: visual resets (2 s delay, no files),
    /// game detection (no store I/O under the fake providers used in tests) and
    /// coordinator stop signals stay untracked, keeping the handshake fast and
    /// free of timing coupling.
    /// </summary>
    private Task TrackBackgroundWork(Task operation)
    {
        lock (_backgroundWorkGate) _backgroundWork.Add(operation);
        _ = operation.ContinueWith(t =>
        {
            lock (_backgroundWorkGate) _backgroundWork.Remove(t);
            if (t.IsFaulted) _logger.Warn($"Benchmark background work failed: {t.Exception?.InnerException?.Message}");
        }, TaskScheduler.Default);
        return operation;
    }

    internal bool HasPendingBackgroundWork
    {
        get { lock (_backgroundWorkGate) return _backgroundWork.Count > 0; }
    }

    /// <summary>
    /// Test/lifecycle handshake: awaits all tracked file-bearing background work,
    /// including work cascaded by completions (a refresh that auto-selects a
    /// session queues a result load). Throws <see cref="TimeoutException"/> when
    /// the drain does not finish in time instead of deleting the store
    /// underneath a live reader (the former
    /// <c>BenchmarkViewModelWorkflowTests.Cleanup</c> IOException flake).
    /// Faulted background work surfaces its original exception here.
    /// </summary>
    internal async Task WaitForBackgroundWorkAsync(TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            Task[] snapshot;
            lock (_backgroundWorkGate)
            {
                _backgroundWork.RemoveWhere(t => t.IsCompleted);
                if (_backgroundWork.Count == 0) return;
                snapshot = _backgroundWork.ToArray();
            }
            TimeSpan remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
                throw new TimeoutException($"Benchmark background work did not drain within {timeout.TotalSeconds:F0} s.");
            await Task.WhenAll(snapshot).WaitAsync(remaining).ConfigureAwait(false);
        }
    }
}
