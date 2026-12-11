using System.Diagnostics;
using System.IO;
using System.Threading;
using FrameHub.Core.Logging;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Models.SessionOptimization;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Benchmarking;
using FrameHub.Core.Services.Library;
using FrameHub.Core.Services.SessionOptimization;

namespace FrameHub.App.Services;

public sealed record SessionOptimizationStartResult
{
    public bool Success { get; init; }
    public string ErrorCode { get; init; } = string.Empty;
    public int SuspendedCount { get; init; }
    public int FailedCount { get; init; }
    public bool TaskbarHidden { get; init; }
    public bool PowerPlanSwitched { get; init; }
    public string Message { get; init; } = string.Empty;
}

public sealed record SessionOptimizationRestoreResult
{
    public bool Success { get; init; }
    public string ErrorCode { get; init; } = string.Empty;
    public int ResumedCount { get; init; }
    public int FailedCount { get; init; }
    public int RemainingCount { get; init; }
    public bool TaskbarRestored { get; init; }
    public bool PowerPlanRestored { get; init; }
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Read-only view of the temporary active-game session CPU control state.
/// The session token is an opaque coordinator-generated identity for optimistic
/// targeting; it is never a PID or process reference.
/// </summary>
public sealed record SessionCpuStateResult
{
    public bool Available { get; init; }
    public string UnavailableReason { get; init; } = string.Empty;
    public bool ProtectedGame { get; init; }
    public Guid? SessionToken { get; init; }
    public string? LibraryItemId { get; init; }
    public string? GameDisplayName { get; init; }
    public string? GameProcessName { get; init; }
    public bool TemporaryOverrideActive { get; init; }
    public SessionCpuSelection? CurrentSelection { get; init; }
    public SessionCpuSelection? OverrideSelection { get; init; }
    public SessionCpuSelection? BaselineSelection { get; init; }
    public ProcessPriorityClass? CurrentPriority { get; init; }
    public ProcessPriorityClass? OverridePriority { get; init; }
    public ProcessPriorityClass? BaselinePriority { get; init; }
    public SessionCpuTopology? Topology { get; init; }
}

public sealed record SessionCpuMutationResult
{
    public bool Success { get; init; }
    public string ErrorCode { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public SessionCpuStateResult? State { get; init; }
}

/// <summary>
/// Authoritative application-level coordinator for Session Optimization.
/// Manages active session state, process suspension/resumption, taskbar hiding,
/// persistence and concurrency gating across Desktop UI and remote Companion requests.
/// </summary>
public sealed class SessionOptimizationCoordinator : IDisposable, IAsyncDisposable
{
    private const string ExplorerRuleId = "explorer";

    private readonly SessionStateService _stateService;
    private readonly SessionOptimizationSettingsService _settingsService;
    private readonly ProcessSuspendService _suspendService;
    private readonly TaskbarVisibilityService _taskbarService;
    private readonly PowerPlanService _powerPlanService;
    private readonly LibraryService _libraryService;
    private readonly IBenchmarkOperationArbiter? _benchmarkArbiter;
    private readonly IActiveGameMonitor? _activeGameMonitor;
    private readonly ISessionCpuControlBackend? _sessionCpuBackend;
    private readonly ILogger _logger;

    private readonly SemaphoreSlim _mutationGate = new(1, 1);
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private readonly object _stateLock = new();
    private readonly object _lifecycleLock = new();
    private readonly object _sessionCpuLock = new();
    private readonly CancellationTokenSource _shutdownCts = new();
    private readonly TaskCompletionSource _operationsDrained = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private ActiveSessionState? _activeSession;
    private SessionCpuOverrideState? _sessionCpuState;
    private int _activeOperations;
    private bool _shutdownStarted;
    private bool _gatesDisposed;
    private bool _loadedStateRequiresConservativeRecovery;

    private sealed class SessionStartContext
    {
        public required ActiveSessionState Journal { get; init; }
        public required SessionOptimizationSettings Settings { get; init; }
        public required SessionGameSuspendSettings GameSettings { get; init; }
        public required IReadOnlyList<SuspendCandidate> Candidates { get; init; }
        public required bool TaskbarRequested { get; init; }
        public required bool PowerPlanRequested { get; init; }
        public int FailedCount { get; set; }
    }

    private sealed record SessionStartPreparation(
        SessionStartContext? Context,
        SessionOptimizationStartResult? Failure);

    private sealed record SessionStartMutationPlan(
        TaskbarVisibilityState? OriginalTaskbarVisibility,
        bool TaskbarRequested,
        bool PowerPlanRequested,
        Guid? OriginalPowerPlanGuid);

    private sealed record RecoverySideEffectResult(
        bool Required,
        bool Restored,
        bool ManualRecoveryRequired,
        SessionOptimizationRestoreResult? Failure)
    {
        public bool RequiredAndRestored => Required && Restored;
    }

    public ActiveSessionState? ActiveSession
    {
        get
        {
            lock (_stateLock)
            {
                return _activeSession;
            }
        }
        private set
        {
            lock (_stateLock)
            {
                _activeSession = value;
            }
            SessionStateChanged?.Invoke(this, value);
        }
    }

    public bool IsSessionActive => ActiveSession?.IsActive == true;

    /// <summary>
    /// True while session recovery data must be preserved and destructive data
    /// operations (full user-data wipe) must refuse. Covers every state that
    /// could still need to restore processes, taskbar, power plan or other
    /// system mutations: an active session, a pending recovery even with
    /// <c>IsActive == false</c>, any non-terminal recovery phase
    /// (Prepared/Applying/Restoring/RollingBack), a session mutation running
    /// right now, and a recovery journal loaded at startup that has not been
    /// resolved yet.
    /// </summary>
    public bool HasUnresolvedRecoveryState
    {
        get
        {
            ActiveSessionState? session = ActiveSession;
            if (session is not null)
            {
                if (session.IsActive || session.IsRecoveryPending)
                {
                    return true;
                }

                if (session.RecoveryPhase is SessionRecoveryPhase.Prepared
                    or SessionRecoveryPhase.Applying
                    or SessionRecoveryPhase.Restoring
                    or SessionRecoveryPhase.RollingBack)
                {
                    return true;
                }
            }

            lock (_lifecycleLock)
            {
                if (_activeOperations > 0)
                {
                    return true;
                }
            }

            return _loadedStateRequiresConservativeRecovery;
        }
    }

    public event EventHandler<ActiveSessionState?>? SessionStateChanged;

    public SessionOptimizationCoordinator(
        ProcessScannerService? processScanner = null,
        SessionStateService? stateService = null,
        SessionOptimizationSettingsService? settingsService = null,
        ProcessSuspendService? suspendService = null,
        TaskbarVisibilityService? taskbarService = null,
        LibraryService? libraryService = null,
        ILogger? logger = null,
        IBenchmarkOperationArbiter? benchmarkArbiter = null,
        IActiveGameMonitor? activeGameMonitor = null,
        ISessionCpuControlBackend? sessionCpuBackend = null,
        PowerPlanService? powerPlanService = null)
    {
        processScanner ??= new ProcessScannerService(new ProcessService());
        _stateService = stateService ?? new SessionStateService();
        _settingsService = settingsService ?? new SessionOptimizationSettingsService();
        _suspendService = suspendService ?? new ProcessSuspendService(processScanner.ObservationProvider);
        _taskbarService = taskbarService ?? new TaskbarVisibilityService();
        _powerPlanService = powerPlanService ?? new PowerPlanService();
        _libraryService = libraryService ?? new LibraryService();
        _benchmarkArbiter = benchmarkArbiter;
        _activeGameMonitor = activeGameMonitor;
        _sessionCpuBackend = sessionCpuBackend;
        _logger = logger ?? LoggerService.Instance;

        _activeSession = _stateService.Load();
        _loadedStateRequiresConservativeRecovery = _activeSession != null;
    }

    public SessionOptimizationSettings LoadSettings()
    {
        return _settingsService.Load();
    }

    public void SaveSettings(SessionOptimizationSettings settings)
    {
        _settingsService.Save(settings);
    }

    public IReadOnlyList<LibraryItem> LoadLibraryGames()
    {
        return _libraryService.LoadItems()
            .Where(item => item.Type == LibraryItemType.Game)
            .OrderBy(item => item.DisplayName)
            .ToList();
    }

    public IReadOnlyList<BackgroundProcessRule> BuildRules(
        SessionOptimizationSettings settings,
        LibraryItem? game)
    {
        return BackgroundProcessRuleFactory.CreateDefaultRules(settings, GetGameSettings(game?.Id, settings));
    }

    public IReadOnlySet<string> GetRuleCoveredProcessNames(
        SessionOptimizationSettings settings,
        LibraryItem? game)
    {
        return GetRuleCoveredProcessNames(BuildRules(settings, game));
    }

    public async Task<SessionProcessSnapshot> CaptureProcessSnapshotAsync(CancellationToken cancellationToken = default)
    {
        if (!TryEnterOperation())
        {
            throw new ObjectDisposedException(nameof(SessionOptimizationCoordinator));
        }

        try
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdownCts.Token);
            return await CaptureProcessSnapshotCoreAsync(linkedCts.Token).ConfigureAwait(false);
        }
        finally
        {
            ExitOperation();
        }
    }

    private async Task<SessionProcessSnapshot> CaptureProcessSnapshotCoreAsync(CancellationToken cancellationToken)
    {
        await _scanGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await _suspendService.CaptureProcessSnapshotAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _scanGate.Release();
        }
    }

    public IReadOnlyList<RunningProcessGroup> GetRunningProcessGroups(
        SessionProcessSnapshot snapshot,
        LibraryItem? currentGame,
        IEnumerable<LibraryItem>? allGames = null)
    {
        var protectedNames = GetProtectedProcessNames(currentGame, allGames);
        return _suspendService.GetRunningProcessGroups(snapshot, protectedNames);
    }

    public IReadOnlyList<SuspendCandidate> BuildCandidates(
        SessionProcessSnapshot snapshot,
        LibraryItem? game,
        SessionOptimizationSettings settings,
        IEnumerable<LibraryItem>? allGames = null)
    {
        var gameSettings = GetGameSettings(game?.Id, settings);
        var allRules = BuildRules(settings, game);
        var enabledRules = allRules.Where(x => x.IsEnabled);
        var ruleCoveredProcessNames = GetRuleCoveredProcessNames(allRules);

        IEnumerable<string> customProcesses = gameSettings.ManualProcessRulesEnabled
            ? gameSettings.CustomProcessEnabledStates
                .Where(x => x.Value)
                .Select(x => x.Key)
                .Where(x => !ruleCoveredProcessNames.Contains(ProcessSuspendService.NormalizeProcessName(x)))
            : Enumerable.Empty<string>();

        var protectedNames = GetProtectedProcessNames(game, allGames);
        return _suspendService.BuildCandidates(snapshot, enabledRules, customProcesses, protectedNames);
    }

    public async Task<SessionOptimizationStartResult> StartSessionAsync(
        string trigger,
        LibraryItem? gameItem,
        CancellationToken cancellationToken = default)
    {
        if (!TryEnterOperation())
        {
            return CoordinatorStoppingStartResult();
        }

        try
        {
            if (gameItem == null)
            {
                return new SessionOptimizationStartResult
                {
                    Success = false,
                    ErrorCode = "no_game",
                    Message = "No game item specified."
                };
            }

            // Non-queuing gate: reject concurrent start/restore immediately
            if (!_mutationGate.Wait(0))
            {
                return new SessionOptimizationStartResult
                {
                    Success = false,
                    ErrorCode = "operation_in_progress",
                    Message = "Another session optimization operation is in progress."
                };
            }

            IDisposable? benchmarkLease = null;
            try
            {
                if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease))
                {
                    return BenchmarkActiveStartResult();
                }

                if (IsSessionActive)
                {
                    return new SessionOptimizationStartResult
                    {
                        Success = false,
                        ErrorCode = "already_active",
                        Message = "A session optimization session is already active."
                    };
                }

                return await ExecuteSessionStartTransactionAsync(trigger, gameItem, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.Error($"Failed to start session optimization: {ex.Message}", ex);
                return new SessionOptimizationStartResult
                {
                    Success = false,
                    ErrorCode = "apply_failed",
                    Message = "Session optimization could not be started."
                };
            }
            finally
            {
                benchmarkLease?.Dispose();
                _mutationGate.Release();
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    private async Task<SessionOptimizationStartResult> ExecuteSessionStartTransactionAsync(
        string trigger,
        LibraryItem gameItem,
        CancellationToken cancellationToken)
    {
        SessionStartContext? context = null;
        ActiveSessionState? journal = null;

        try
        {
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdownCts.Token);
            SessionStartPreparation preparation = await PrepareSessionStartAsync(trigger, gameItem, linkedCts.Token).ConfigureAwait(false);
            if (preparation.Failure is not null) return preparation.Failure;

            context = preparation.Context ?? throw new InvalidOperationException("Session start preparation returned no plan.");
            journal = context.Journal;

            if (!ApplyPlannedSuspensions(context, linkedCts.Token))
                return RollBackFailedStart(journal, context.FailedCount);

            string? taskbarError = ApplyTaskbarMutation(context);
            if (taskbarError is not null)
                return RollBackFailedStart(journal, context.FailedCount, taskbarError);

            string? powerPlanError = ApplyPowerPlanMutation(context, linkedCts.Token);
            if (powerPlanError is not null)
                return RollBackFailedStart(journal, context.FailedCount, powerPlanError);

            return CompleteSessionStart(context, trigger, gameItem);
        }
        catch (Exception ex)
        {
            return HandleSessionStartException(ex, journal, context);
        }
    }

    private async Task<SessionStartPreparation> PrepareSessionStartAsync(
        string trigger,
        LibraryItem gameItem,
        CancellationToken cancellationToken)
    {
        SessionOptimizationSettings settings = LoadSettings();
        SessionProcessSnapshot snapshot = await CaptureProcessSnapshotCoreAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        List<SuspendCandidate> candidates = BuildCandidates(snapshot, gameItem, settings).ToList();
        SessionGameSuspendSettings gameSettings = GetGameSettings(gameItem.Id, settings);
        SessionStartMutationPlan? mutationPlan = CaptureSessionStartMutations(
            settings,
            gameSettings,
            out SessionOptimizationStartResult? mutationFailure);
        if (mutationPlan is null) return new SessionStartPreparation(null, mutationFailure);

        if (!HasPlannedSessionWork(candidates, mutationPlan))
        {
            return new SessionStartPreparation(null, new SessionOptimizationStartResult
            {
                Success = false,
                ErrorCode = "no_candidates",
                Message = "No active background processes to suspend."
            });
        }

        DateTime now = DateTime.UtcNow;
        var journal = new ActiveSessionState
        {
            IsActive = true,
            Trigger = trigger,
            GameId = gameItem.Id,
            GameName = gameItem.DisplayName,
            GameProcessName = gameItem.ProcessName,
            StartedAtUtc = now,
            LastUpdatedAtUtc = now,
            RecoveryPhase = SessionRecoveryPhase.Prepared,
            TaskbarHideRequested = mutationPlan.TaskbarRequested,
            OriginalTaskbarVisibility = mutationPlan.OriginalTaskbarVisibility,
            PowerPlanChangeRequested = mutationPlan.PowerPlanRequested,
            OriginalPowerPlanGuid = mutationPlan.OriginalPowerPlanGuid,
            IsRecoveryPending = true,
            PlannedProcesses = candidates.Select(CreatePlannedRecord).ToList()
        };

        // The write-ahead record is the authority: no external mutation may occur before this succeeds.
        if (!SaveJournal(journal))
            return new SessionStartPreparation(null, StatePersistFailedStartResult(failedCount: 0));

        return new SessionStartPreparation(new SessionStartContext
        {
            Journal = journal,
            Settings = settings,
            GameSettings = gameSettings,
            Candidates = candidates,
            TaskbarRequested = mutationPlan.TaskbarRequested,
            PowerPlanRequested = mutationPlan.PowerPlanRequested
        }, null);
    }

    private SessionStartMutationPlan? CaptureSessionStartMutations(
        SessionOptimizationSettings settings,
        SessionGameSuspendSettings gameSettings,
        out SessionOptimizationStartResult? failure)
    {
        TaskbarVisibilityState? originalTaskbarVisibility = settings.HideTaskbarDuringSession
            ? _taskbarService.CaptureVisibilityState()
            : null;
        bool taskbarRequested = originalTaskbarVisibility is not null;

        bool powerPlanConfigured = gameSettings.ApplyPowerPlanOverride ?? settings.ApplyPowerPlanOverride;
        Guid? originalPowerPlan = powerPlanConfigured
            ? _powerPlanService.GetActivePowerScheme()
            : null;
        if (powerPlanConfigured && !originalPowerPlan.HasValue)
        {
            failure = new SessionOptimizationStartResult
            {
                Success = false,
                ErrorCode = "power_plan_read_failed",
                Message = "Could not determine the active Windows power plan."
            };
            return null;
        }

        bool powerPlanRequested = powerPlanConfigured
            && originalPowerPlan.HasValue
            && originalPowerPlan.Value != PowerPlanService.HighPerformanceSchemeGuid;
        failure = null;
        return new SessionStartMutationPlan(
            originalTaskbarVisibility,
            taskbarRequested,
            powerPlanRequested,
            originalPowerPlan);
    }

    private static bool HasPlannedSessionWork(
        IReadOnlyCollection<SuspendCandidate> candidates,
        SessionStartMutationPlan mutationPlan) =>
        candidates.Count > 0 || mutationPlan.TaskbarRequested || mutationPlan.PowerPlanRequested;

    private SessionOptimizationStartResult HandleSessionStartException(
        Exception exception,
        ActiveSessionState? journal,
        SessionStartContext? context)
    {
        if (exception is OperationCanceledException)
            return HandleSessionStartCancellation(journal, context);

        _logger.Error($"Failed to start session optimization: {exception.Message}", exception);
        return journal is not null
            ? RollBackFailedStart(journal, context?.FailedCount ?? 0, "apply_failed")
            : new SessionOptimizationStartResult
            {
                Success = false,
                ErrorCode = "apply_failed",
                Message = "Session optimization could not be started."
            };
    }

    private SessionOptimizationStartResult HandleSessionStartCancellation(
        ActiveSessionState? journal,
        SessionStartContext? context)
    {
        bool coordinatorStopping = _shutdownCts.IsCancellationRequested;
        string errorCode = coordinatorStopping ? "coordinator_stopping" : "cancelled";
        if (journal is not null)
            return RollBackFailedStart(journal, context?.FailedCount ?? 0, errorCode);

        return coordinatorStopping
            ? CoordinatorStoppingStartResult()
            : new SessionOptimizationStartResult
            {
                Success = false,
                ErrorCode = "cancelled",
                Message = "Session start was cancelled."
            };
    }

    private bool ApplyPlannedSuspensions(SessionStartContext context, CancellationToken cancellationToken)
    {
        ActiveSessionState journal = context.Journal;
        foreach (SuspendCandidate candidate in context.Candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            SuspendedProcessRecord planned = FindRecord(journal.PlannedProcesses, candidate.ProcessId)
                ?? CreatePlannedRecord(candidate);
            journal.RecoveryPhase = SessionRecoveryPhase.Applying;
            journal.PendingSuspension = planned;
            if (!SaveJournal(journal))
            {
                // The intent was not durable and the suspend call has not begun.
                journal.PendingSuspension = null;
                return false;
            }

            SessionActionResult processResult = _suspendService.SuspendProcesses([candidate]);
            context.FailedCount += processResult.FailedCount;
            journal.PlannedProcesses.RemoveAll(record => SameProcessIdentity(record, planned));
            if (processResult.Records.Count > 0)
                journal.SuspendedProcesses.Add(processResult.Records[0]);
            journal.PendingSuspension = null;

            if (!SaveJournal(journal)) return false;
        }

        return true;
    }

    private string? ApplyTaskbarMutation(SessionStartContext context)
    {
        if (!context.TaskbarRequested) return null;

        ActiveSessionState journal = context.Journal;
        journal.TaskbarMutationPending = true;
        if (!SaveJournal(journal))
        {
            // The taskbar call has not begun, so this in-memory intent is not ambiguous.
            journal.TaskbarMutationPending = false;
            return "state_persist_failed";
        }

        bool hidden = _taskbarService.HideTaskbars();
        journal.TaskbarHidden = hidden;
        // A false result cannot prove that no taskbar window was changed before an error.
        journal.TaskbarMutationPending = !hidden;
        if (!SaveJournal(journal)) return "state_persist_failed";

        return !hidden && journal.SuspendedProcesses.Count == 0 && !context.PowerPlanRequested
            ? "no_candidates"
            : null;
    }

    private string? ApplyPowerPlanMutation(SessionStartContext context, CancellationToken cancellationToken)
    {
        if (!context.PowerPlanRequested || !context.Journal.OriginalPowerPlanGuid.HasValue) return null;
        cancellationToken.ThrowIfCancellationRequested();

        ActiveSessionState journal = context.Journal;
        journal.PowerPlanMutationPending = true;
        journal.AppliedPowerPlanGuid = PowerPlanService.HighPerformanceSchemeGuid;
        if (!SaveJournal(journal))
        {
            journal.PowerPlanMutationPending = false;
            journal.AppliedPowerPlanGuid = null;
            return "state_persist_failed";
        }

        bool switched = _powerPlanService.SetActivePowerScheme(PowerPlanService.HighPerformanceSchemeGuid);
        if (!switched)
        {
            journal.PowerPlanChanged = false;
            journal.PowerPlanMutationPending = false;
            journal.AppliedPowerPlanGuid = null;
            return "power_plan_set_failed";
        }

        journal.PowerPlanChanged = true;
        journal.PowerPlanMutationPending = false;
        return SaveJournal(journal) ? null : "state_persist_failed";
    }

    private SessionOptimizationStartResult CompleteSessionStart(
        SessionStartContext context,
        string trigger,
        LibraryItem gameItem)
    {
        ActiveSessionState journal = context.Journal;
        journal.RecoveryPhase = SessionRecoveryPhase.Active;
        journal.IsRecoveryPending = false;
        journal.TaskbarHideRequested = false;
        journal.PowerPlanChangeRequested = false;
        if (!SaveJournal(journal)) return RollBackFailedStart(journal, context.FailedCount);

        ActiveSession = journal;
        _loadedStateRequiresConservativeRecovery = false;
        _logger.Info($"Session optimization started ({trigger}) for '{gameItem.DisplayName}'. Suspended: {journal.SuspendedProcesses.Count}, Failed: {context.FailedCount}, Taskbar: {journal.TaskbarHidden}, PowerPlan: {journal.PowerPlanChanged}.");

        if (context.GameSettings.ApplyPriorityOverride || context.Settings.ApplyGamePriorityOverride)
        {
            SessionCpuStateResult cpuState = GetSessionCpuState();
            if (cpuState.Available && cpuState.SessionToken.HasValue)
                ApplySessionPriorityOverrideCore(cpuState.SessionToken.Value, ProcessPriorityClass.AboveNormal);
        }

        return new SessionOptimizationStartResult
        {
            Success = true,
            ErrorCode = "applied",
            SuspendedCount = journal.SuspendedProcesses.Count,
            FailedCount = context.FailedCount,
            TaskbarHidden = journal.TaskbarHidden,
            PowerPlanSwitched = journal.PowerPlanChanged,
            Message = $"Session started. Suspended {journal.SuspendedProcesses.Count} processes."
        };
    }

    public async Task<SessionOptimizationRestoreResult> StopSessionAsync(CancellationToken cancellationToken = default)
    {
        if (!TryEnterOperation())
        {
            return CoordinatorStoppingRestoreResult();
        }

        try
        {
            // Non-queuing gate: reject concurrent start/restore immediately
            if (!_mutationGate.Wait(0))
            {
                return new SessionOptimizationRestoreResult
                {
                    Success = false,
                    ErrorCode = "operation_in_progress",
                    Message = "Another session optimization operation is in progress."
                };
            }

            IDisposable? benchmarkLease = null;
            try
            {
                if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease))
                {
                    return BenchmarkActiveRestoreResult();
                }

                lock (_sessionCpuLock)
                {
                    if (_sessionCpuState?.PriorityOverride is not null && _sessionCpuState.PriorityBaseline is not null && _sessionCpuBackend != null)
                    {
                        ProcessPriorityClass? cur = _sessionCpuBackend.GetCurrentPriority(_sessionCpuState.Identity);
                        if (cur == _sessionCpuState.PriorityOverride)
                        {
                            _sessionCpuBackend.ApplyPriority(_sessionCpuState.Identity, _sessionCpuState.PriorityBaseline.Value);
                        }
                        _sessionCpuState.PriorityOverride = null;
                    }
                }

                var currentSession = ActiveSession;
                if (currentSession?.IsActive != true)
                {
                    return new SessionOptimizationRestoreResult
                    {
                        Success = false,
                        ErrorCode = "not_active",
                        Message = "No active session optimization session to restore."
                    };
                }

                return RestoreStateCore(currentSession, SessionRecoveryPhase.Restoring);
            }
            catch (OperationCanceledException) when (_shutdownCts.IsCancellationRequested)
            {
                return CoordinatorStoppingRestoreResult();
            }
            catch (Exception ex)
            {
                _logger.Error($"Failed to restore session optimization: {ex.Message}", ex);
                return new SessionOptimizationRestoreResult
                {
                    Success = false,
                    ErrorCode = "restore_failed",
                    Message = "Session optimization could not be restored."
                };
            }
            finally
            {
                benchmarkLease?.Dispose();
                _mutationGate.Release();
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    // ---------------------------------------------------------------------------
    // Temporary active-game session CPU control (Companion V2)
    // ---------------------------------------------------------------------------

    /// <summary>
    /// Current state of temporary session CPU control for the authoritative active game.
    /// The target is always resolved server-side from the ActiveGameMonitor snapshot;
    /// callers never supply a PID, path, or process name.
    /// </summary>
    public SessionCpuStateResult GetSessionCpuState()
    {
        if (_activeGameMonitor is null || _sessionCpuBackend is null)
        {
            return new SessionCpuStateResult { Available = false, UnavailableReason = "session_cpu_unavailable" };
        }

        ActiveGameSnapshot? snapshot = _activeGameMonitor.CurrentSnapshot;
        SessionCpuOverrideState state = ReconcileSessionCpuState(snapshot);
        return BuildSessionCpuState(state, snapshot);
    }

    /// <summary>
    /// Applies a temporary CPU scheduling override to the authoritative active game.
    /// Fails closed on stale session token, protected games, benchmark activity,
    /// missing/changed process identity, or invalid selections. The first override for
    /// a session captures the actual current scheduling state as the restore baseline.
    /// </summary>
    public SessionCpuMutationResult ApplySessionCpuOverride(Guid sessionToken, OptimizationMode mode, long mask)
    {
        if (!TryEnterOperation())
        {
            return SessionCpuError("coordinator_stopping", "Session Optimization is shutting down.");
        }

        try
        {
            if (!_mutationGate.Wait(0))
            {
                return SessionCpuError("operation_in_progress", "Another session optimization operation is in progress.");
            }

            IDisposable? benchmarkLease = null;
            try
            {
                if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease))
                {
                    return SessionCpuError("benchmark_active", "CPU configuration cannot change while a benchmark is active.");
                }

                if (_activeGameMonitor is null || _sessionCpuBackend is null)
                {
                    return SessionCpuError("session_cpu_unavailable", "Session CPU control is unavailable.");
                }

                ActiveGameSnapshot? snapshot = _activeGameMonitor.CurrentSnapshot;
                if (snapshot is null)
                {
                    return SessionCpuError("no_game", "No active game detected.");
                }

                SessionCpuOverrideState state = ReconcileSessionCpuState(snapshot);
                if (state.Token != sessionToken)
                {
                    return SessionCpuStale(state, snapshot);
                }

                if (IsProtectedActiveGame(snapshot))
                {
                    return SessionCpuFailure(state, snapshot, "protected_game", "CPU control is unavailable for this protected game.");
                }

                if (!_sessionCpuBackend.IsValidSelection(mode, mask))
                {
                    return SessionCpuError("invalid_selection", "The selected CPU configuration is not valid for this system.");
                }

                if (_sessionCpuBackend.ResolveFreshIdentity(snapshot.Process) is null)
                {
                    return SessionCpuError("target_lost", "The game process exited or changed; no changes were made.");
                }

                lock (_sessionCpuLock)
                {
                    if (state.Override is null)
                    {
                        SessionCpuSelection? baseline = _sessionCpuBackend.GetCurrentSelection(snapshot.Process.ProcessId);
                        if (baseline is null)
                        {
                            // Without a readable baseline a safe restore is impossible; fail closed.
                            return SessionCpuError("baseline_unavailable", "The current CPU configuration could not be read, so a temporary change was refused.");
                        }
                        state.Baseline = baseline;
                    }
                }

                string applied = _sessionCpuBackend.ApplySelection(snapshot.Process.ProcessId, new SessionCpuSelection(mode, mask));
                if (!applied.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.Warn($"Session CPU override failed for '{snapshot.LibraryItem.DisplayName}': {applied}");
                    return SessionCpuError("apply_failed", "The CPU configuration could not be applied.");
                }

                lock (_sessionCpuLock)
                {
                    state.Override = new SessionCpuSelection(mode, mask);
                }

                _logger.Info($"Temporary session CPU override applied to '{snapshot.LibraryItem.DisplayName}' ({mode}, mask 0x{mask:X}).");
                return new SessionCpuMutationResult
                {
                    Success = true,
                    ErrorCode = "applied",
                    Message = "Temporary CPU configuration applied.",
                    State = BuildSessionCpuState(state, snapshot)
                };
            }
            finally
            {
                benchmarkLease?.Dispose();
                _mutationGate.Release();
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    /// <summary>
    /// Restores the captured pre-override CPU scheduling state (which equals the applied
    /// profile settings when a profile was in effect). Idempotent; never guesses a
    /// baseline and never restores against a process that exited or was reused.
    /// </summary>
    public SessionCpuMutationResult ResetSessionCpuOverride(Guid sessionToken)
    {
        if (!TryEnterOperation())
        {
            return SessionCpuError("coordinator_stopping", "Session Optimization is shutting down.");
        }

        try
        {
            if (!_mutationGate.Wait(0))
            {
                return SessionCpuError("operation_in_progress", "Another session optimization operation is in progress.");
            }

            IDisposable? benchmarkLease = null;
            try
            {
                if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease))
                {
                    return SessionCpuError("benchmark_active", "CPU configuration cannot change while a benchmark is active.");
                }

                if (_activeGameMonitor is null || _sessionCpuBackend is null)
                {
                    return SessionCpuError("session_cpu_unavailable", "Session CPU control is unavailable.");
                }

                ActiveGameSnapshot? snapshot = _activeGameMonitor.CurrentSnapshot;
                if (snapshot is null)
                {
                    return SessionCpuError("no_game", "No active game detected.");
                }

                SessionCpuOverrideState state = ReconcileSessionCpuState(snapshot);
                if (state.Token != sessionToken)
                {
                    return SessionCpuStale(state, snapshot);
                }

                lock (_sessionCpuLock)
                {
                    if (state.Override is null)
                    {
                        // Idempotent: nothing to restore.
                        return new SessionCpuMutationResult
                        {
                            Success = true,
                            ErrorCode = "restored",
                            Message = "CPU configuration already matches the session baseline.",
                            State = BuildSessionCpuState(state, snapshot)
                        };
                    }

                    if (IsProtectedActiveGame(snapshot))
                    {
                        return SessionCpuFailure(state, snapshot, "protected_game", "CPU control is unavailable for this protected game.");
                    }

                    SessionCpuSelection baseline = state.Baseline ?? throw new InvalidOperationException("Session CPU override without a captured baseline.");

                    if (_sessionCpuBackend.ResolveFreshIdentity(snapshot.Process) is null)
                    {
                        return SessionCpuError("target_lost", "The game process exited or changed; no changes were made.");
                    }

                    string applied = _sessionCpuBackend.ApplySelection(snapshot.Process.ProcessId, baseline);
                    if (!applied.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
                    {
                        _logger.Warn($"Session CPU restore failed for '{snapshot.LibraryItem.DisplayName}': {applied}");
                        return SessionCpuError("apply_failed", "The CPU configuration could not be restored.");
                    }

                    state.Override = null;
                }

                _logger.Info($"Temporary session CPU override restored for '{snapshot.LibraryItem.DisplayName}'.");
                return new SessionCpuMutationResult
                {
                    Success = true,
                    ErrorCode = "restored",
                    Message = "CPU configuration restored.",
                    State = BuildSessionCpuState(state, snapshot)
                };
            }
            finally
            {
                benchmarkLease?.Dispose();
                _mutationGate.Release();
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    /// <summary>
    /// Temporarily adjusts the priority of the authoritative active game for the duration of the session.
    /// Reversible, opt-in; fails closed if benchmarks are running, the game is protected by anti-cheat,
    /// target identity changed/exited, or an unsupported priority class is requested.
    /// Only Normal and AboveNormal priorities are permitted.
    /// </summary>
    public SessionCpuMutationResult ApplySessionPriorityOverride(Guid sessionToken, ProcessPriorityClass priority)
    {
        if (priority is not (ProcessPriorityClass.Normal or ProcessPriorityClass.AboveNormal))
        {
            return SessionCpuError("invalid_priority", "Only Normal and AboveNormal process priorities are supported for gaming sessions.");
        }

        if (!TryEnterOperation())
        {
            return SessionCpuError("coordinator_stopping", "Session Optimization is shutting down.");
        }

        try
        {
            if (!_mutationGate.Wait(0))
            {
                return SessionCpuError("operation_in_progress", "Another session optimization operation is in progress.");
            }

            IDisposable? benchmarkLease = null;
            try
            {
                if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease))
                {
                    return SessionCpuError("benchmark_active", "Process priority cannot change while a benchmark is active.");
                }

                return ApplySessionPriorityOverrideCore(sessionToken, priority);
            }
            finally
            {
                benchmarkLease?.Dispose();
                _mutationGate.Release();
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    private SessionCpuMutationResult ApplySessionPriorityOverrideCore(Guid sessionToken, ProcessPriorityClass priority)
    {
        if (_activeGameMonitor is null || _sessionCpuBackend is null)
        {
            return SessionCpuError("session_cpu_unavailable", "Session CPU control is unavailable.");
        }

        ActiveGameSnapshot? snapshot = _activeGameMonitor.CurrentSnapshot;
        if (snapshot is null)
        {
            return SessionCpuError("no_game", "No active game detected.");
        }

        SessionCpuOverrideState state = ReconcileSessionCpuState(snapshot);
        if (state.Token != sessionToken)
        {
            return SessionCpuStale(state, snapshot);
        }

        if (IsProtectedActiveGame(snapshot))
        {
            return SessionCpuFailure(state, snapshot, "protected_game", "Priority control is unavailable for this protected game.");
        }

        if (_sessionCpuBackend.ResolveFreshIdentity(snapshot.Process) is null)
        {
            return SessionCpuError("target_lost", "The game process exited or changed; no changes were made.");
        }

        lock (_sessionCpuLock)
        {
            if (state.PriorityBaseline is null)
            {
                ProcessPriorityClass? baseline = _sessionCpuBackend.GetCurrentPriority(snapshot.Process);
                if (baseline is null)
                {
                    return SessionCpuError("baseline_unavailable", "The current process priority could not be read, so a temporary change was refused.");
                }

                state.PriorityBaseline = baseline;
            }
        }

        if (!_sessionCpuBackend.ApplyPriority(snapshot.Process, priority))
        {
            _logger.Warn($"Session priority override failed for '{snapshot.LibraryItem.DisplayName}' (PID {snapshot.Process.ProcessId}, priority {priority}).");
            return SessionCpuError("apply_failed", "The process priority could not be applied.");
        }

        lock (_sessionCpuLock)
        {
            state.PriorityOverride = priority;
        }

        _logger.Info($"Temporary session priority override applied to '{snapshot.LibraryItem.DisplayName}' ({priority}).");
        return new SessionCpuMutationResult
        {
            Success = true,
            ErrorCode = "applied",
            Message = "Temporary process priority applied.",
            State = BuildSessionCpuState(state, snapshot)
        };
    }

    /// <summary>
    /// Restores the captured pre-override process priority. Idempotent; never guesses a
    /// baseline and never restores against a process that exited, was reused, or was modified externally.
    /// </summary>
    public SessionCpuMutationResult ResetSessionPriorityOverride(Guid sessionToken)
    {
        if (!TryEnterOperation())
        {
            return SessionCpuError("coordinator_stopping", "Session Optimization is shutting down.");
        }

        try
        {
            if (!_mutationGate.Wait(0))
            {
                return SessionCpuError("operation_in_progress", "Another session optimization operation is in progress.");
            }

            IDisposable? benchmarkLease = null;
            try
            {
                if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease))
                {
                    return SessionCpuError("benchmark_active", "Process priority cannot change while a benchmark is active.");
                }

                if (_activeGameMonitor is null || _sessionCpuBackend is null)
                {
                    return SessionCpuError("session_cpu_unavailable", "Session CPU control is unavailable.");
                }

                ActiveGameSnapshot? snapshot = _activeGameMonitor.CurrentSnapshot;
                if (snapshot is null)
                {
                    return SessionCpuError("no_game", "No active game detected.");
                }

                SessionCpuOverrideState state = ReconcileSessionCpuState(snapshot);
                if (state.Token != sessionToken)
                {
                    return SessionCpuStale(state, snapshot);
                }

                lock (_sessionCpuLock)
                {
                    if (state.PriorityOverride is null)
                    {
                        return new SessionCpuMutationResult
                        {
                            Success = true,
                            ErrorCode = "restored",
                            Message = "Process priority already matches the session baseline.",
                            State = BuildSessionCpuState(state, snapshot)
                        };
                    }

                    if (IsProtectedActiveGame(snapshot))
                    {
                        return SessionCpuFailure(state, snapshot, "protected_game", "Priority control is unavailable for this protected game.");
                    }

                    if (_sessionCpuBackend.ResolveFreshIdentity(snapshot.Process) is null)
                    {
                        state.PriorityOverride = null;
                        state.PriorityBaseline = null;
                        return SessionCpuError("target_lost", "The game process exited or changed; no changes were made.");
                    }

                    ProcessPriorityClass baseline = state.PriorityBaseline
                        ?? throw new InvalidOperationException("Session priority override without a captured baseline.");

                    ProcessPriorityClass? currentPriority = _sessionCpuBackend.GetCurrentPriority(snapshot.Process);
                    if (currentPriority == state.PriorityOverride)
                    {
                        if (!_sessionCpuBackend.ApplyPriority(snapshot.Process, baseline))
                        {
                            _logger.Warn($"Session priority restore failed for '{snapshot.LibraryItem.DisplayName}'.");
                            return SessionCpuError("apply_failed", "The process priority could not be restored.");
                        }
                    }

                    state.PriorityOverride = null;
                }

                _logger.Info($"Temporary session priority override restored for '{snapshot.LibraryItem.DisplayName}'.");
                return new SessionCpuMutationResult
                {
                    Success = true,
                    ErrorCode = "restored",
                    Message = "Process priority restored.",
                    State = BuildSessionCpuState(state, snapshot)
                };
            }
            finally
            {
                benchmarkLease?.Dispose();
                _mutationGate.Release();
            }
        }
        finally
        {
            ExitOperation();
        }
    }

    /// <summary>
    /// Observation-time reconciliation: when the authoritative active game ended or
    /// changed (different library item or process instance), any stale override state is
    /// discarded and a fresh opaque token is issued. No timer or watcher is involved.
    /// </summary>
    private SessionCpuOverrideState ReconcileSessionCpuState(ActiveGameSnapshot? snapshot)
    {
        lock (_sessionCpuLock)
        {
            SessionCpuOverrideState? current = _sessionCpuState;
            bool sameSession = current is not null
                && snapshot is not null
                && string.Equals(current.LibraryItemId, snapshot.LibraryItem.Id, StringComparison.OrdinalIgnoreCase)
                && current.Identity.IsSameInstance(snapshot.Process);
            if (sameSession)
            {
                return current!;
            }

            if (current is not null && current.PriorityOverride is not null && current.PriorityBaseline is not null && _sessionCpuBackend != null)
            {
                ProcessPriorityClass? cur = _sessionCpuBackend.GetCurrentPriority(current.Identity);
                if (cur == current.PriorityOverride)
                {
                    _sessionCpuBackend.ApplyPriority(current.Identity, current.PriorityBaseline.Value);
                }
            }

            _sessionCpuState = snapshot is null
                ? null
                : new SessionCpuOverrideState
                {
                    Token = Guid.NewGuid(),
                    LibraryItemId = snapshot.LibraryItem.Id,
                    GameDisplayName = snapshot.LibraryItem.DisplayName,
                    GameProcessName = snapshot.Process.ProcessName,
                    Identity = snapshot.Process
                };
            return _sessionCpuState!;
        }
    }

    private SessionCpuStateResult BuildSessionCpuState(SessionCpuOverrideState? state, ActiveGameSnapshot? snapshot)
    {
        bool protectedGame = IsProtectedActiveGame(snapshot);
        SessionCpuSelection? current = snapshot is not null
            ? _sessionCpuBackend?.GetCurrentSelection(snapshot.Process.ProcessId)
            : null;
        ProcessPriorityClass? currentPriority = snapshot is not null
            ? _sessionCpuBackend?.GetCurrentPriority(snapshot.Process)
            : null;

        return new SessionCpuStateResult
        {
            Available = snapshot is not null && !protectedGame,
            UnavailableReason = snapshot is null ? "no_game" : protectedGame ? "protected_game" : string.Empty,
            ProtectedGame = protectedGame,
            SessionToken = state?.Token,
            LibraryItemId = state?.LibraryItemId,
            GameDisplayName = snapshot?.LibraryItem.DisplayName,
            GameProcessName = state?.GameProcessName,
            TemporaryOverrideActive = state?.Override is not null || state?.PriorityOverride is not null,
            CurrentSelection = current,
            OverrideSelection = state?.Override,
            BaselineSelection = state?.Baseline,
            CurrentPriority = currentPriority,
            OverridePriority = state?.PriorityOverride,
            BaselinePriority = state?.PriorityBaseline,
            Topology = _sessionCpuBackend?.GetTopology()
        };
    }

    private static bool IsProtectedActiveGame(ActiveGameSnapshot? snapshot)
    {
        if (snapshot is null)
        {
            return false;
        }

        if (RiotGameProcesses.IsProtectedProcessName(snapshot.LibraryItem.ProcessName)
            || RiotGameProcesses.IsProtectedProcessName(snapshot.Process.ProcessName))
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(snapshot.LibraryItem.ExecutablePath)
            && RiotGameProcesses.IsProtectedProcessName(Path.GetFileNameWithoutExtension(snapshot.LibraryItem.ExecutablePath));
    }

    private SessionCpuMutationResult SessionCpuStale(SessionCpuOverrideState state, ActiveGameSnapshot snapshot) =>
        SessionCpuFailure(state, snapshot, "stale_session", "The game session changed; refresh and try again.");

    private SessionCpuMutationResult SessionCpuFailure(SessionCpuOverrideState state, ActiveGameSnapshot snapshot, string errorCode, string message) => new()
    {
        Success = false,
        ErrorCode = errorCode,
        Message = message,
        State = BuildSessionCpuState(state, snapshot)
    };

    private static SessionCpuMutationResult SessionCpuError(string errorCode, string message) => new()
    {
        Success = false,
        ErrorCode = errorCode,
        Message = message
    };

    private sealed class SessionCpuOverrideState
    {
        public Guid Token { get; init; }
        public string LibraryItemId { get; init; } = string.Empty;
        public string GameDisplayName { get; init; } = string.Empty;
        public string GameProcessName { get; init; } = string.Empty;
        public BenchmarkProcessIdentity Identity { get; init; } = new();
        public SessionCpuSelection? Baseline { get; set; }
        public SessionCpuSelection? Override { get; set; }
        public ProcessPriorityClass? PriorityBaseline { get; set; }
        public ProcessPriorityClass? PriorityOverride { get; set; }
    }

    private SessionOptimizationStartResult RollBackFailedStart(
        ActiveSessionState journal,
        int failedCount,
        string errorCode = "state_persist_failed")
    {
        SessionOptimizationRestoreResult rollback = RestoreStateCore(journal, SessionRecoveryPhase.RollingBack);
        bool recoveryPending = ActiveSession?.IsRecoveryPending == true;

        return new SessionOptimizationStartResult
        {
            Success = false,
            ErrorCode = errorCode,
            SuspendedCount = recoveryPending ? RecoveryProcessCount(ActiveSession!) : 0,
            FailedCount = failedCount + rollback.FailedCount,
            TaskbarHidden = recoveryPending && (ActiveSession!.TaskbarHidden || ActiveSession.TaskbarMutationPending),
            PowerPlanSwitched = recoveryPending && (ActiveSession!.PowerPlanChanged || ActiveSession.PowerPlanMutationPending),
            Message = recoveryPending
                ? "Session start failed and rollback is incomplete; durable recovery remains pending."
                : errorCode == "no_candidates"
                    ? "No active background processes to suspend."
                    : errorCode == "cancelled"
                        ? "Session start was cancelled; applied changes were rolled back."
                        : errorCode == "power_plan_read_failed"
                        ? "Could not determine the active Windows power plan."
                        : errorCode == "power_plan_set_failed"
                            ? "Failed to switch Windows power plan; applied changes were rolled back."
                            : errorCode == "state_persist_failed"
                                ? "Session state could not be persisted; applied changes were rolled back."
                                : "Session start failed; applied changes were rolled back."
        };
    }

    private SessionOptimizationRestoreResult RestoreStateCore(
        ActiveSessionState state,
        SessionRecoveryPhase phase)
    {
        PrepareRecoveryState(state, phase);
        if (!SaveJournal(state))
        {
            ActiveSession = state;
            return new SessionOptimizationRestoreResult
            {
                Success = false,
                ErrorCode = "state_persist_failed",
                RemainingCount = RecoveryProcessCount(state),
                TaskbarRestored = false,
                Message = "Recovery could not start because its durable state could not be updated."
            };
        }

        SessionActionResult result = new();
        SessionOptimizationRestoreResult? processFailure = ResolveAmbiguousProcesses(state, result)
            ?? ResumeConfirmedProcesses(state, result);
        if (processFailure is not null) return processFailure;

        RecoverySideEffectResult taskbar = RestoreTaskbarState(state, result);
        if (taskbar.Failure is not null) return taskbar.Failure;

        RecoverySideEffectResult powerPlan = RestorePowerPlanState(
            state,
            result,
            taskbar.Required && taskbar.Restored);
        if (powerPlan.Failure is not null) return powerPlan.Failure;

        return CompleteRecovery(state, result, taskbar, powerPlan);
    }

    private void PrepareRecoveryState(ActiveSessionState state, SessionRecoveryPhase phase)
    {
        state.RecoveryPhase = phase;
        state.IsRecoveryPending = true;
        state.PlannedProcesses.Clear();
        state.TaskbarHideRequested = false;
        state.PowerPlanChangeRequested = false;

        // A journal loaded after restart cannot prove whether a prior resume already happened.
        // Likewise, PendingSuspension and PendingResume straddle native calls. Move every such
        // record into a durable, non-mutating recovery inventory before doing any OS work.
        if (_loadedStateRequiresConservativeRecovery)
        {
            foreach (SuspendedProcessRecord record in state.SuspendedProcesses.ToList())
            {
                AddAmbiguousProcess(state, record);
            }
            state.SuspendedProcesses.Clear();
        }
        if (state.PendingSuspension != null)
        {
            AddAmbiguousProcess(state, state.PendingSuspension);
            state.PendingSuspension = null;
        }
        if (state.PendingResume != null)
        {
            AddAmbiguousProcess(state, state.PendingResume);
            state.PendingResume = null;
        }
        _loadedStateRequiresConservativeRecovery = false;
    }

    private SessionOptimizationRestoreResult? ResolveAmbiguousProcesses(
        ActiveSessionState state,
        SessionActionResult result)
    {
        foreach (SuspendedProcessRecord recoveryRecord in state.AmbiguousProcesses.ToList())
        {
            SessionActionResult processResult;
            try
            {
                processResult = _suspendService.ResolveProcessesWithoutResume([recoveryRecord]);
            }
            catch (Exception ex)
            {
                _logger.Error($"Failed to inspect ambiguous process during session recovery: {ex.Message}", ex);
                processResult = new SessionActionResult { FailedCount = 1 };
            }

            AccumulateResult(result, processResult);

            bool resolved = processResult.Records.Any(record => SameProcessIdentity(record, recoveryRecord));
            if (!resolved) continue;

            state.AmbiguousProcesses.RemoveAll(record => SameProcessIdentity(record, recoveryRecord));
            if (!SaveJournal(state))
            {
                ActiveSession = state;
                return RecoveryProgressPersistFailed(state, result, taskbarRestored: false);
            }
        }

        return null;
    }

    private SessionOptimizationRestoreResult? ResumeConfirmedProcesses(
        ActiveSessionState state,
        SessionActionResult result)
    {
        foreach (SuspendedProcessRecord recoveryRecord in state.SuspendedProcesses.ToList())
        {
            state.SuspendedProcesses.RemoveAll(record => SameProcessIdentity(record, recoveryRecord));
            state.PendingResume = recoveryRecord;
            if (!SaveJournal(state))
            {
                state.PendingResume = null;
                state.SuspendedProcesses.Add(recoveryRecord);
                ActiveSession = state;
                return RecoveryProgressPersistFailed(state, result, taskbarRestored: false);
            }

            SessionActionResult processResult;
            try
            {
                processResult = _suspendService.ResumeProcesses([recoveryRecord]);
            }
            catch (Exception ex)
            {
                _logger.Error($"Failed to resume process during session recovery: {ex.Message}", ex);
                processResult = new SessionActionResult { FailedCount = 1 };
            }
            AccumulateResult(result, processResult);

            bool resolved = processResult.Records.Any(record => SameProcessIdentity(record, recoveryRecord));
            state.PendingResume = null;
            if (!resolved)
            {
                AddAmbiguousProcess(state, recoveryRecord);
            }

            if (!SaveJournal(state))
            {
                ActiveSession = state;
                return RecoveryProgressPersistFailed(state, result, taskbarRestored: false);
            }
        }

        return null;
    }

    private RecoverySideEffectResult RestoreTaskbarState(
        ActiveSessionState state,
        SessionActionResult result)
    {
        bool recoveryRequired = state.TaskbarHidden || state.TaskbarMutationPending;
        bool restored = !recoveryRequired;
        bool manualRecoveryRequired = false;
        if (recoveryRequired)
            restored = TryRestoreTaskbarVisibility(state, out manualRecoveryRequired);

        if (restored)
        {
            state.TaskbarHidden = false;
            state.TaskbarMutationPending = false;
            state.OriginalTaskbarVisibility = null;
            if (recoveryRequired && !SaveJournal(state))
            {
                ActiveSession = state;
                return new RecoverySideEffectResult(
                    recoveryRequired,
                    restored,
                    manualRecoveryRequired,
                    RecoveryProgressPersistFailed(state, result, taskbarRestored: true));
            }
        }

        return new RecoverySideEffectResult(recoveryRequired, restored, manualRecoveryRequired, null);
    }

    private bool TryRestoreTaskbarVisibility(ActiveSessionState state, out bool manualRecoveryRequired)
    {
        manualRecoveryRequired = false;
        if (state.OriginalTaskbarVisibility is null)
        {
            manualRecoveryRequired = true;
            return false;
        }

        try
        {
            return _taskbarService.RestoreVisibilityState(state.OriginalTaskbarVisibility);
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to restore original taskbar state during session recovery: {ex.Message}", ex);
            return false;
        }
    }

    private RecoverySideEffectResult RestorePowerPlanState(
        ActiveSessionState state,
        SessionActionResult result,
        bool taskbarRestored)
    {
        bool recoveryRequired = state.PowerPlanChanged || state.PowerPlanMutationPending;
        bool restored = !recoveryRequired;
        bool manualRecoveryRequired = false;
        if (recoveryRequired)
            restored = TryRestoreOriginalPowerPlan(state, out manualRecoveryRequired);

        if (restored)
        {
            bool prevPowerPlanChanged = state.PowerPlanChanged;
            bool prevPowerPlanMutationPending = state.PowerPlanMutationPending;
            Guid? prevOriginalGuid = state.OriginalPowerPlanGuid;
            Guid? prevAppliedGuid = state.AppliedPowerPlanGuid;

            state.PowerPlanChanged = false;
            state.PowerPlanMutationPending = false;
            state.OriginalPowerPlanGuid = null;
            state.AppliedPowerPlanGuid = null;
            if (recoveryRequired && !SaveJournal(state))
            {
                state.PowerPlanChanged = prevPowerPlanChanged;
                state.PowerPlanMutationPending = prevPowerPlanMutationPending;
                state.OriginalPowerPlanGuid = prevOriginalGuid;
                state.AppliedPowerPlanGuid = prevAppliedGuid;
                ActiveSession = state;
                return new RecoverySideEffectResult(
                    recoveryRequired,
                    restored,
                    manualRecoveryRequired,
                    RecoveryProgressPersistFailed(
                        state,
                        result,
                        taskbarRestored: taskbarRestored,
                        powerPlanRestored: false));
            }
        }

        return new RecoverySideEffectResult(recoveryRequired, restored, manualRecoveryRequired, null);
    }

    private bool TryRestoreOriginalPowerPlan(ActiveSessionState state, out bool manualRecoveryRequired)
    {
        manualRecoveryRequired = false;
        if (state.OriginalPowerPlanGuid == null || state.AppliedPowerPlanGuid == null)
        {
            _logger.Warn("Session recovery: power plan state is incomplete (missing original or target GUID). Failing closed to prevent accidental override.");
            manualRecoveryRequired = true;
            return false;
        }

        Guid? currentScheme = _powerPlanService.GetActivePowerScheme();
        if (!currentScheme.HasValue)
        {
            _logger.Warn("Session recovery: unable to read current power scheme. Failing closed to prevent accidental override.");
            manualRecoveryRequired = true;
            return false;
        }
        if (currentScheme.Value == state.OriginalPowerPlanGuid.Value)
        {
            _logger.Info($"Power plan is already restored to original scheme ({currentScheme.Value}).");
            return true;
        }
        if (currentScheme.Value != state.AppliedPowerPlanGuid.Value)
        {
            _logger.Info($"External power plan change detected ({currentScheme.Value}). Preserving user selection.");
            return true;
        }

        try
        {
            bool restored = _powerPlanService.SetActivePowerScheme(state.OriginalPowerPlanGuid.Value);
            if (!restored)
                _logger.Warn($"Failed to restore original power scheme ({state.OriginalPowerPlanGuid.Value}) during session recovery.");
            return restored;
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to restore original power scheme during session recovery: {ex.Message}", ex);
            return false;
        }
    }

    private SessionOptimizationRestoreResult CompleteRecovery(
        ActiveSessionState state,
        SessionActionResult result,
        RecoverySideEffectResult taskbar,
        RecoverySideEffectResult powerPlan)
    {
        if (RecoveryNeedsFollowUp(state, taskbar, powerPlan))
            return PreserveIncompleteRecovery(state, result, taskbar, powerPlan);

        return ClearRecoveredState(state, result, taskbar, powerPlan);
    }

    private bool RecoveryNeedsFollowUp(
        ActiveSessionState state,
        RecoverySideEffectResult taskbar,
        RecoverySideEffectResult powerPlan) =>
        RecoveryProcessCount(state) > 0 || !taskbar.Restored || !powerPlan.Restored;

    private SessionOptimizationRestoreResult PreserveIncompleteRecovery(
        ActiveSessionState state,
        SessionActionResult result,
        RecoverySideEffectResult taskbar,
        RecoverySideEffectResult powerPlan)
    {
        state.IsRecoveryPending = true;
        ActiveSession = state;
        if (!SaveJournal(state))
        {
            int remainingCount = RecoveryProcessCount(state);
            return new SessionOptimizationRestoreResult
            {
                Success = false,
                ErrorCode = "state_persist_failed",
                ResumedCount = result.SuccessCount,
                FailedCount = result.FailedCount,
                RemainingCount = remainingCount,
                TaskbarRestored = taskbar.Required && taskbar.Restored,
                PowerPlanRestored = powerPlan.Required && powerPlan.Restored,
                Message = "Recovery remains pending and its updated state could not be persisted."
            };
        }

        return BuildIncompleteRecoveryResult(state, result, taskbar, powerPlan);
    }

    private SessionOptimizationRestoreResult BuildIncompleteRecoveryResult(
        ActiveSessionState state,
        SessionActionResult result,
        RecoverySideEffectResult taskbar,
        RecoverySideEffectResult powerPlan)
    {
        int remainingCount = RecoveryProcessCount(state);
        _logger.Warn($"Session restoration partial. Resumed: {result.SuccessCount}, Remaining: {remainingCount}, Taskbar restored: {taskbar.Restored}, PowerPlan restored: {powerPlan.Restored}.");
        bool manualRecoveryRequired = state.AmbiguousProcesses.Count > 0
            || state.PendingResume != null
            || state.PendingSuspension != null
            || taskbar.ManualRecoveryRequired
            || powerPlan.ManualRecoveryRequired;
        return new SessionOptimizationRestoreResult
        {
            Success = false,
            ErrorCode = manualRecoveryRequired ? "restore_manual_required" : "restore_partial",
            ResumedCount = result.SuccessCount,
            FailedCount = result.FailedCount,
            RemainingCount = remainingCount,
            TaskbarRestored = taskbar.RequiredAndRestored,
            PowerPlanRestored = powerPlan.RequiredAndRestored,
            Message = manualRecoveryRequired
                ? "Automatic recovery stopped because prior OS-change ownership is ambiguous. End listed processes, restore taskbar state, or restore power plan manually, then retry."
                : "Restore incomplete; durable recovery remains pending."
        };
    }

    private SessionOptimizationRestoreResult ClearRecoveredState(
        ActiveSessionState state,
        SessionActionResult result,
        RecoverySideEffectResult taskbar,
        RecoverySideEffectResult powerPlan)
    {
        // Persist a truthful, fully recovered record before deleting it. If deletion fails, the
        // empty recovery journal is safe to retry and cannot cause a second OS mutation.
        state.IsRecoveryPending = true;
        if (!SaveJournal(state))
        {
            ActiveSession = state;
            return RecoveryProgressPersistFailed(
                state,
                result,
                taskbar.RequiredAndRestored,
                powerPlan.RequiredAndRestored);
        }

        if (!_stateService.Clear())
        {
            state.IsRecoveryPending = true;
            ActiveSession = state;
            return new SessionOptimizationRestoreResult
            {
                Success = false,
                ErrorCode = "state_clear_failed",
                ResumedCount = result.SuccessCount,
                FailedCount = result.FailedCount,
                RemainingCount = 0,
                TaskbarRestored = taskbar.RequiredAndRestored,
                PowerPlanRestored = powerPlan.RequiredAndRestored,
                Message = "System state was restored, but persistent recovery metadata could not be cleared."
            };
        }

        ActiveSession = null;
        _logger.Info($"Session optimization restored. Resumed: {result.SuccessCount}, Failed: {result.FailedCount}, Taskbar restored: {taskbar.Required && taskbar.Restored}, PowerPlan restored: {powerPlan.Required && powerPlan.Restored}.");
        return new SessionOptimizationRestoreResult
        {
            Success = true,
            ErrorCode = "restored",
            ResumedCount = result.SuccessCount,
            FailedCount = result.FailedCount,
            RemainingCount = 0,
            TaskbarRestored = taskbar.RequiredAndRestored,
            PowerPlanRestored = powerPlan.RequiredAndRestored,
            Message = $"Session restored. Resumed {result.SuccessCount} processes."
        };
    }

    private static void AccumulateResult(SessionActionResult destination, SessionActionResult source)
    {
        destination.SuccessCount += source.SuccessCount;
        destination.ResolvedCount += source.ResolvedCount;
        destination.StaleProcessCount += source.StaleProcessCount;
        destination.FailedCount += source.FailedCount;
        destination.Records.AddRange(source.Records);
        destination.Messages.AddRange(source.Messages);
    }

    private static SessionOptimizationRestoreResult RecoveryProgressPersistFailed(
        ActiveSessionState state,
        SessionActionResult result,
        bool taskbarRestored,
        bool powerPlanRestored = false) => new()
    {
        Success = false,
        ErrorCode = "state_persist_failed",
        ResumedCount = result.SuccessCount,
        FailedCount = result.FailedCount,
        RemainingCount = RecoveryProcessCount(state),
        TaskbarRestored = taskbarRestored,
        PowerPlanRestored = powerPlanRestored,
        Message = "Recovery progress could not be persisted; durable recovery remains retryable."
    };

    private bool SaveJournal(ActiveSessionState state)
    {
        state.LastUpdatedAtUtc = DateTime.UtcNow;
        return _stateService.Save(state);
    }

    private static SuspendedProcessRecord CreatePlannedRecord(SuspendCandidate candidate) => new()
    {
        ProcessId = candidate.ProcessId,
        ProcessName = candidate.ProcessName,
        ProcessStartTimeUtc = candidate.ProcessStartTimeUtc,
        RuleId = candidate.RuleId,
        RuleName = candidate.RuleName,
        ExecutablePath = candidate.ExecutablePath,
        SuspendedAtUtc = default
    };

    private static SuspendedProcessRecord? FindRecord(IEnumerable<SuspendedProcessRecord> records, int processId) =>
        records.FirstOrDefault(record => record.ProcessId == processId);

    private static List<SuspendedProcessRecord> GetRecoveryProcessRecords(ActiveSessionState state)
    {
        var records = state.SuspendedProcesses.ToList();
        foreach (SuspendedProcessRecord ambiguous in state.AmbiguousProcesses)
        {
            if (!records.Any(record => SameProcessIdentity(record, ambiguous))) records.Add(ambiguous);
        }
        if (state.PendingSuspension != null && !records.Any(record => SameProcessIdentity(record, state.PendingSuspension)))
        {
            records.Add(state.PendingSuspension);
        }
        if (state.PendingResume != null && !records.Any(record => SameProcessIdentity(record, state.PendingResume)))
        {
            records.Add(state.PendingResume);
        }
        return records;
    }

    private static void AddAmbiguousProcess(ActiveSessionState state, SuspendedProcessRecord record)
    {
        if (!state.AmbiguousProcesses.Any(existing => SameProcessIdentity(existing, record)))
        {
            state.AmbiguousProcesses.Add(record);
        }
    }

    private static int RecoveryProcessCount(ActiveSessionState state) => GetRecoveryProcessRecords(state).Count;

    private static bool SameProcessIdentity(SuspendedProcessRecord left, SuspendedProcessRecord right) =>
        left.ProcessId == right.ProcessId && left.ProcessStartTimeUtc == right.ProcessStartTimeUtc;

    private static SessionOptimizationStartResult StatePersistFailedStartResult(int failedCount) => new()
    {
        Success = false,
        ErrorCode = "state_persist_failed",
        SuspendedCount = 0,
        FailedCount = failedCount,
        TaskbarHidden = false,
        Message = "Session recovery state could not be persisted; no system changes were made."
    };

    private static SessionGameSuspendSettings GetGameSettings(string? gameId, SessionOptimizationSettings settings)
    {
        if (string.IsNullOrWhiteSpace(gameId))
        {
            return new SessionGameSuspendSettings();
        }

        if (!settings.GameSettings.TryGetValue(gameId, out var gameSettings) || gameSettings == null)
        {
            gameSettings = new SessionGameSuspendSettings();
            settings.GameSettings[gameId] = gameSettings;
        }

        return gameSettings;
    }

    private static HashSet<string> GetRuleCoveredProcessNames(IEnumerable<BackgroundProcessRule> rules)
    {
        return rules
            .SelectMany(rule => rule.ProcessNames)
            .Select(ProcessSuspendService.NormalizeProcessName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private IEnumerable<string> GetProtectedProcessNames(LibraryItem? currentGame, IEnumerable<LibraryItem>? allGames)
    {
        var names = new List<string>();

        if (!string.IsNullOrWhiteSpace(currentGame?.ProcessName))
        {
            names.Add(currentGame.ProcessName!);
        }

        if (allGames != null)
        {
            names.AddRange(allGames
                .Where(x => !string.IsNullOrWhiteSpace(x.ProcessName))
                .Select(x => x.ProcessName!));
        }
        else
        {
            try
            {
                var libraryGames = _libraryService.LoadItems()
                    .Where(x => x.Type == LibraryItemType.Game && !string.IsNullOrWhiteSpace(x.ProcessName))
                    .Select(x => x.ProcessName!);
                names.AddRange(libraryGames);
            }
            catch
            {
                // Fall back to current game only if library load fails
            }
        }

        return names;
    }

    private bool TryEnterOperation()
    {
        lock (_lifecycleLock)
        {
            if (_shutdownStarted)
            {
                return false;
            }

            _activeOperations++;
            return true;
        }
    }

    private void ExitOperation()
    {
        lock (_lifecycleLock)
        {
            _activeOperations--;
            if (_shutdownStarted && _activeOperations == 0)
            {
                _operationsDrained.TrySetResult();
            }
        }
    }

    public async Task<bool> ShutdownAsync(TimeSpan? timeout = null)
    {
        Task drainTask;
        lock (_lifecycleLock)
        {
            if (!_shutdownStarted)
            {
                _shutdownStarted = true;
                if (_activeOperations == 0)
                {
                    _operationsDrained.TrySetResult();
                }
            }
            drainTask = _operationsDrained.Task;
        }

        try { _shutdownCts.Cancel(); } catch (ObjectDisposedException) { }

        TimeSpan waitTimeout = timeout ?? TimeSpan.FromSeconds(10);
        try
        {
            await drainTask.WaitAsync(waitTimeout).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            _ = drainTask.ContinueWith(
                _ => DisposeSynchronizationPrimitives(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            return false;
        }

        DisposeSynchronizationPrimitives();
        return true;
    }

    private void DisposeSynchronizationPrimitives()
    {
        lock (_lifecycleLock)
        {
            if (_gatesDisposed)
            {
                return;
            }

            _gatesDisposed = true;
            _mutationGate.Dispose();
            _scanGate.Dispose();
            _shutdownCts.Dispose();
        }
    }

    private static SessionOptimizationStartResult CoordinatorStoppingStartResult() => new()
    {
        Success = false,
        ErrorCode = "coordinator_stopping",
        Message = "Session Optimization is shutting down."
    };

    private static SessionOptimizationStartResult BenchmarkActiveStartResult() => new()
    {
        Success = false,
        ErrorCode = "benchmark_active",
        Message = "Session Optimization cannot change system state while a benchmark is active."
    };

    private static SessionOptimizationRestoreResult CoordinatorStoppingRestoreResult() => new()
    {
        Success = false,
        ErrorCode = "coordinator_stopping",
        Message = "Session Optimization is shutting down."
    };

    private static SessionOptimizationRestoreResult BenchmarkActiveRestoreResult() => new()
    {
        Success = false,
        ErrorCode = "benchmark_active",
        Message = "Session Optimization cannot change system state while a benchmark is active."
    };

    public async ValueTask DisposeAsync()
    {
        await ShutdownAsync().ConfigureAwait(false);
    }

    public void Dispose()
    {
        Task.Run(async () => await ShutdownAsync().ConfigureAwait(false)).GetAwaiter().GetResult();
    }
}
