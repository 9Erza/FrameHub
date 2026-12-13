using System.Globalization;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Logging;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Models.SessionOptimization;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Benchmarking;

namespace FrameHub.App.ViewModels;

/// <summary>What the session bar shows. Exactly one applies at a time.</summary>
public enum SessionBarState
{
    NoGame,
    Idle,
    Armed,
    StartFailed,
    Starting,
    Restoring,
    Active,
    ActiveBenchmark,
    Recovery,
    Benchmark
}

/// <summary>The existing owners the session bar reads and calls.</summary>
internal sealed record SessionBarSources(
    SessionOptimizationCoordinator Session,
    IBenchmarkCaptureCoordinator Benchmark,
    ProcessScannerService ProcessScanner,
    Func<LibraryItem, Task<GamingQuickActionResult>> Start,
    Func<Task<SessionOptimizationRestoreResult>> Restore);

/// <summary>
/// Presentation of the global session bar: the chosen game, the session state and the one action
/// that fits it. Session lifecycle stays with <see cref="SessionOptimizationCoordinator"/> and
/// benchmark arbitration with the capture coordinator; this view model only reads them and calls
/// <see cref="GamingQuickActionService"/>.
/// </summary>
public sealed class SessionBarViewModel : ViewModelBase, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly SessionBarSources _sources;
    private readonly Func<bool> _isAutoArmed;
    private readonly Dispatcher _uiDispatcher;
    private ActiveSessionState? _session;
    private LibraryItem? _selectedGame;
    private bool _isStarting;
    private bool _isRestoring;
    private bool _startFailed;
    private bool _isSelectedGameRunning;
    private string _resultMessage = string.Empty;
    private LibraryItem? _artGame;
    private ImageSource? _gameArt;
    private bool _disposed;

    public SessionBarViewModel(LocalizationService localization, AppRuntimeService runtime, Func<bool>? isAutoArmed = null)
        : this(localization, new SessionBarSources(
            runtime.SessionOptimizationCoordinator,
            runtime.BenchmarkCoordinator,
            runtime.ProcessScanner,
            game => runtime.GamingQuickActions.StartGamingModeAsync(game),
            () => runtime.GamingQuickActions.StopGamingModeAsync()), isAutoArmed)
    {
    }

    internal SessionBarViewModel(LocalizationService localization, SessionBarSources sources, Func<bool>? isAutoArmed = null)
    {
        _localization = localization;
        _sources = sources;
        _isAutoArmed = isAutoArmed ?? (() => false);
        _uiDispatcher = Dispatcher.CurrentDispatcher;
        ActionCommand = new RelayCommand(
            async _ => await (IsRestoreAction ? RestoreAsync() : StartAsync()),
            _ => IsActionEnabled);
        ShowListCommand = new RelayCommand(_ => NavigationRequested?.Invoke("Session"));
        _sources.Session.SessionStateChanged += OnSessionStateChanged;
        _sources.Benchmark.StateChanged += OnBenchmarkStateChanged;
        _session = _sources.Session.ActiveSession;
        _ = RefreshAsync();
    }

    public Action<string>? NavigationRequested { get; set; }
    public ICommand ActionCommand { get; }
    public ICommand ShowListCommand { get; }

    public IReadOnlyList<LibraryItem> Games { get; private set; } = Array.Empty<LibraryItem>();
    public bool HasGames => Games.Count > 0;
    public bool HasNoGames => !HasGames;

    public LibraryItem? SelectedGame
    {
        get => _selectedGame;
        set
        {
            if (!SetProperty(ref _selectedGame, value)) return;
            ClearResult();
            Present();
            _ = RefreshSelectedGameRunningStateAsync();
        }
    }

    /// <summary>Display only; never authorizes a process change.</summary>
    public bool IsSelectedGameRunning
    {
        get => _isSelectedGameRunning;
        private set => SetProperty(ref _isSelectedGameRunning, value);
    }

    public SessionBarState State
    {
        get
        {
            if (_isRestoring) return SessionBarState.Restoring;
            if (_session?.IsRecoveryPending == true) return SessionBarState.Recovery;
            if (_isStarting) return SessionBarState.Starting;
            if (IsSessionActive) return IsBenchmarkActive ? SessionBarState.ActiveBenchmark : SessionBarState.Active;
            if (IsBenchmarkActive) return SessionBarState.Benchmark;
            if (SelectedGame == null) return SessionBarState.NoGame;
            if (_startFailed) return SessionBarState.StartFailed;
            return _isAutoArmed() ? SessionBarState.Armed : SessionBarState.Idle;
        }
    }

    private bool IsSessionActive => _session?.IsActive == true;
    private bool IsBenchmarkActive => _sources.Benchmark.IsActive;

    /// <summary>The single action restores a session and otherwise launches the chosen game.</summary>
    public bool IsRestoreAction => State is SessionBarState.Active or SessionBarState.ActiveBenchmark
        or SessionBarState.Recovery or SessionBarState.Restoring;

    public bool IsActionEnabled => State switch
    {
        SessionBarState.Idle or SessionBarState.Armed or SessionBarState.StartFailed => true,
        SessionBarState.Active => true,
        // The coordinator refuses to restore while a capture owns the machine.
        SessionBarState.Recovery => !IsBenchmarkActive,
        _ => false
    };

    public string ActionText => State switch
    {
        SessionBarState.Starting => T("SessionBar.Action.Starting"),
        SessionBarState.Restoring => T("SessionBar.Action.Restoring"),
        _ => T(IsRestoreAction ? "SessionBar.Action.Restore" : "SessionBar.Action.Start")
    };

    public string Headline => T("SessionBar.State." + State switch
    {
        SessionBarState.NoGame or SessionBarState.Idle => "Idle",
        var state => state.ToString()
    });

    public string Detail => State switch
    {
        SessionBarState.NoGame => T("SessionBar.Detail.NoGame"),
        SessionBarState.Idle => _resultMessage.Length > 0 ? _resultMessage : SuspendedText(0),
        SessionBarState.Armed => $"{T("SessionBar.Detail.Armed")} · {SuspendedText(0)}",
        SessionBarState.StartFailed => _resultMessage,
        SessionBarState.Starting => T("SessionBar.Detail.Starting"),
        SessionBarState.Restoring => T("SessionBar.Detail.Restoring"),
        SessionBarState.Active => _resultMessage.Length > 0 ? _resultMessage : SuspendedText(SuspendedCount),
        SessionBarState.ActiveBenchmark => $"{SuspendedText(SuspendedCount)} · {T("SessionBar.Detail.RestoreAfterCapture")}",
        SessionBarState.Recovery => RecoveryDetail(),
        _ => T("SessionBar.Detail.Benchmark")
    };

    /// <summary>A session covers its own game; the choice is fixed until it is restored.</summary>
    public bool CanChangeGame => HasGames && !IsSessionActive && !_isStarting && !_isRestoring
        && _session?.IsRecoveryPending != true;

    public bool ShowSessionList => IsSessionActive || _session?.IsRecoveryPending == true;
    public string ShowListText => T("SessionBar.ShowList");

    public string GameName => !CanChangeGame && !string.IsNullOrWhiteSpace(_session?.GameName)
        ? _session!.GameName!
        : SelectedGame?.DisplayName ?? T("SessionBar.NoGame");

    public string GameCaption => T(CanChangeGame || !HasGames ? "SessionBar.ChangeGame" : "SessionBar.SessionGame");
    public string SelectorName => T("SessionBar.SelectGame");

    /// <summary>Cover or icon of the shown game; null until loaded or when there is none.</summary>
    public ImageSource? GameArt => _gameArt;
    public string GameInitials => Initials(GameName);

    /// <summary>Up to two initials, for a game without any local picture.</summary>
    internal static string Initials(string? name)
    {
        var letters = (name ?? string.Empty)
            .Split([' ', '-', ':', '_', '.'], StringSplitOptions.RemoveEmptyEntries)
            .Where(word => char.IsLetterOrDigit(word[0]))
            .Take(2)
            .Select(word => char.ToUpperInvariant(word[0]));
        return string.Concat(letters);
    }

    /// <summary>Re-reads the library and the current session; no scan of its own.</summary>
    public async Task RefreshAsync()
    {
        try
        {
            string? selectedId = _selectedGame?.Id;
            Games = _sources.Session.LoadLibraryGames();
            OnPropertyChanged(nameof(Games));
            OnPropertyChanged(nameof(HasGames));
            OnPropertyChanged(nameof(HasNoGames));

            var selection = Games.FirstOrDefault(game => game.Id.Equals(selectedId, StringComparison.OrdinalIgnoreCase))
                ?? Games.FirstOrDefault();
            _session = _sources.Session.ActiveSession;
            if (!ReferenceEquals(_selectedGame, selection))
            {
                // Reloading the library must not erase the outcome of the last action.
                bool sameGame = selection != null && string.Equals(selection.Id, selectedId, StringComparison.OrdinalIgnoreCase);
                _selectedGame = selection;
                if (!sameGame) ClearResult();
                OnPropertyChanged(nameof(SelectedGame));
            }

            Present();
            await RefreshSelectedGameRunningStateAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Library load or observation unavailable; keep the last presented state.
            LoggerService.Instance.Warn($"Session bar refresh failed: {ex.Message}");
        }
    }

    /// <summary>Re-raises everything shown; used after a language or automation change.</summary>
    public void Present()
    {
        LibraryItem? shown = CanChangeGame ? SelectedGame : SessionGame() ?? SelectedGame;
        if (!ReferenceEquals(shown, _artGame))
        {
            _artGame = shown;
            _gameArt = null;
            if (shown != null) _ = LoadArtAsync(shown);
        }

        OnPropertyChanged(string.Empty);
    }

    private async Task LoadArtAsync(LibraryItem game)
    {
        ImageSource? art = await GameIconCache.LoadArtAsync(game).ConfigureAwait(false);
        OnUiThread(() =>
        {
            if (!ReferenceEquals(_artGame, game)) return;
            _gameArt = art;
            OnPropertyChanged(nameof(GameArt));
        });
    }

    private async Task RefreshSelectedGameRunningStateAsync()
    {
        var game = _selectedGame;
        if (game == null)
        {
            IsSelectedGameRunning = false;
            return;
        }

        try
        {
            var runningIds = await _sources.ProcessScanner.FindRunningLibraryItemIdsAsync(new[] { game }).ConfigureAwait(false);
            if (ReferenceEquals(_selectedGame, game)) IsSelectedGameRunning = runningIds.Contains(game.Id);
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Warn($"Running-game check failed: {ex.Message}");
            IsSelectedGameRunning = false;
        }
    }

    private async Task StartAsync()
    {
        if (_selectedGame is not { } game || !IsActionEnabled) return;

        ClearResult();
        _isStarting = true;
        Present();
        try
        {
            GamingQuickActionResult result = await _sources.Start(game).ConfigureAwait(true);
            _startFailed = !result.Success;
            _resultMessage = result.Success ? string.Empty : DescribeStartFailure(result, game);
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Error($"Launch and optimize failed: {ex.Message}", ex);
            _startFailed = true;
            _resultMessage = T("SessionBar.Error.Generic");
        }
        finally
        {
            _isStarting = false;
        }

        await RefreshAsync().ConfigureAwait(true);
    }

    private async Task RestoreAsync()
    {
        if (!IsActionEnabled) return;

        ClearResult();
        _isRestoring = true;
        Present();
        try
        {
            var result = await _sources.Restore().ConfigureAwait(true);
            _resultMessage = result.Success
                ? string.Format(_localization.UiCulture, T("SessionBar.Result.Restored"), result.ResumedCount)
                : DescribeRestoreFailure(result.ErrorCode);
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Error($"Session restore failed: {ex.Message}", ex);
            _resultMessage = T("SessionBar.Error.RestoreFailed");
        }
        finally
        {
            _isRestoring = false;
            _session = _sources.Session.ActiveSession;
            Present();
        }
    }

    private static readonly Dictionary<string, string> StartErrorTextKeys = new(StringComparer.Ordinal)
    {
        ["no_candidates"] = "SessionBar.Result.NoCandidates",
        ["not_launchable"] = "SessionBar.Error.NotLaunchable",
        ["executable_missing"] = "Library.ExecutableMissing",
        ["launch_failed"] = "Library.LaunchFailed",
        ["benchmark_active"] = "SessionBar.Error.BenchmarkActive",
        ["launch_in_progress"] = "SessionBar.Error.LaunchInProgress",
        ["operation_in_progress"] = "SessionBar.Error.Busy",
        ["already_active"] = "SessionBar.Error.AlreadyActive",
        ["state_persist_failed"] = "SessionBar.Error.SessionFailed",
        ["apply_failed"] = "SessionBar.Error.SessionFailed",
        ["coordinator_stopping"] = "SessionBar.Error.SessionFailed",
        ["no_game"] = "SessionBar.Error.SessionFailed",
    };

    private string DescribeStartFailure(GamingQuickActionResult result, LibraryItem game)
    {
        string launched = result.Stage == "SessionStart" && result.Launched
            ? string.Format(_localization.UiCulture, T("SessionBar.Result.LaunchedOnly"), game.DisplayName) + " "
            : string.Empty;

        return launched + T(result.ErrorCode is { } code && StartErrorTextKeys.TryGetValue(code, out string? key)
            ? key
            : "SessionBar.Error.Generic");
    }

    private string DescribeRestoreFailure(string errorCode) => T(errorCode switch
    {
        "not_active" => "SessionBar.Error.RestoreNotActive",
        "benchmark_active" => "SessionBar.Error.BenchmarkActive",
        "operation_in_progress" => "SessionBar.Error.Busy",
        _ => "SessionBar.Error.RestoreFailed"
    });

    private int SuspendedCount => _session?.SuspendedProcesses.Count ?? 0;

    private string RecoveryDetail()
    {
        string count = SuspendedText(SessionOptimizationViewModel.GetRecoveryProcessCount(_session!));
        string note = IsBenchmarkActive ? T("SessionBar.Detail.RestoreAfterCapture") : _resultMessage;
        return note.Length > 0 ? $"{count} · {note}" : count;
    }

    // Polish needs three plural forms (1 proces, 3 procesy, 5 procesów); English uses two.
    private string SuspendedText(int count)
    {
        string form = count == 1 ? "One"
            : count % 10 is >= 2 and <= 4 && count % 100 is < 12 or > 14 ? "Few"
            : "Many";
        return string.Format(_localization.UiCulture, T("SessionBar.Suspended." + form), count);
    }

    private LibraryItem? SessionGame() => Games.FirstOrDefault(game =>
        string.Equals(game.Id, _session?.GameId, StringComparison.OrdinalIgnoreCase));

    private void ClearResult()
    {
        _resultMessage = string.Empty;
        _startFailed = false;
    }

    private string T(string key) => _localization.T(key);

    private void OnSessionStateChanged(object? sender, ActiveSessionState? session) => OnUiThread(() =>
    {
        // A session started elsewhere makes an earlier failure or restore note stale.
        if (session?.IsActive == true && !IsSessionActive) ClearResult();
        _session = session;
        Present();
    });

    private void OnBenchmarkStateChanged(object? sender, BenchmarkCaptureStateSnapshot state) => OnUiThread(Present);

    private void OnUiThread(Action action)
    {
        if (_disposed) return;
        UiThreadDispatch.Post(() =>
        {
            if (!_disposed) action();
        }, _uiDispatcher);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _sources.Session.SessionStateChanged -= OnSessionStateChanged;
        _sources.Benchmark.StateChanged -= OnBenchmarkStateChanged;
    }
}
