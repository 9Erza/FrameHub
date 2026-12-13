using System.Diagnostics;
using System.IO;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services.Benchmarking;
using FrameHub.Core.Services.Library;
using FrameHub.Core.Services.SessionOptimization;

namespace FrameHub.App.Services;

/// <summary>Temporary CPU and priority control of the authoritative active game.</summary>
public sealed partial class SessionOptimizationCoordinator
{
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
        SessionCpuOverrideState? state = ReconcileSessionCpuState(snapshot);
        return state is null && snapshot is not null
            ? new SessionCpuStateResult { Available = false, UnavailableReason = "benchmark_active" }
            : BuildSessionCpuState(state, snapshot);
    }

    /// <summary>
    /// Applies a temporary CPU scheduling override to the authoritative active game.
    /// Fails closed on stale session token, protected games, benchmark activity,
    /// missing/changed process identity, or invalid selections. The first override for
    /// a session captures the actual current scheduling state as the restore baseline.
    /// </summary>
    public SessionCpuMutationResult ApplySessionCpuOverride(Guid sessionToken, OptimizationMode mode, long mask) =>
        MutateSessionTarget(sessionToken, SessionCpuOutcome.CpuBenchmarkActive, target => ApplyCpuSelection(target, new SessionCpuSelection(mode, mask)));

    /// <summary>
    /// Restores the captured pre-override CPU scheduling state (which equals the applied
    /// profile settings when a profile was in effect). Idempotent; never guesses a
    /// baseline and never restores against a process that exited or was reused.
    /// </summary>
    public SessionCpuMutationResult ResetSessionCpuOverride(Guid sessionToken) =>
        MutateSessionTarget(sessionToken, SessionCpuOutcome.CpuBenchmarkActive, RestoreCpuSelection);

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
            return Refused(SessionCpuOutcome.InvalidPriority);
        }

        return MutateSessionTarget(sessionToken, SessionCpuOutcome.PriorityBenchmarkActive, target => ApplyPriorityClass(target, priority));
    }

    /// <summary>
    /// Restores the captured pre-override process priority. Idempotent; never guesses a
    /// baseline and never restores against a process that exited, was reused, or was modified externally.
    /// </summary>
    public SessionCpuMutationResult ResetSessionPriorityOverride(Guid sessionToken) =>
        MutateSessionTarget(sessionToken, SessionCpuOutcome.PriorityBenchmarkActive, RestorePriorityClass);

    /// <summary>What a session mutation reports. The codes are part of the Companion API contract.</summary>
    private sealed record SessionCpuOutcome(string Code, string Message)
    {
        public static SessionCpuOutcome InvalidPriority { get; } = new("invalid_priority", "Only Normal and AboveNormal process priorities are supported for gaming sessions.");
        public static SessionCpuOutcome CoordinatorStopping { get; } = new("coordinator_stopping", "Session Optimization is shutting down.");
        public static SessionCpuOutcome OperationInProgress { get; } = new("operation_in_progress", "Another session optimization operation is in progress.");
        public static SessionCpuOutcome Unavailable { get; } = new("session_cpu_unavailable", "Session CPU control is unavailable.");
        public static SessionCpuOutcome NoGame { get; } = new("no_game", "No active game detected.");
        public static SessionCpuOutcome InvalidSelection { get; } = new("invalid_selection", "The selected CPU configuration is not valid for this system.");
        public static SessionCpuOutcome CpuBaselineUnavailable { get; } = new("baseline_unavailable", "The current CPU configuration could not be read, so a temporary change was refused.");
        public static SessionCpuOutcome CpuNotApplied { get; } = new("apply_failed", "The CPU configuration could not be applied.");
        public static SessionCpuOutcome CpuNotRestored { get; } = new("apply_failed", "The CPU configuration could not be restored.");
        public static SessionCpuOutcome PriorityBaselineUnavailable { get; } = new("baseline_unavailable", "The current process priority could not be read, so a temporary change was refused.");
        public static SessionCpuOutcome PriorityNotApplied { get; } = new("apply_failed", "The process priority could not be applied.");
        public static SessionCpuOutcome PriorityNotRestored { get; } = new("apply_failed", "The process priority could not be restored.");
        public static SessionCpuOutcome TargetLost { get; } = new("target_lost", "The game process exited or changed; no changes were made.");
        public static SessionCpuOutcome StaleSession { get; } = new("stale_session", "The game session changed; refresh and try again.");
        public static SessionCpuOutcome CpuProtectedGame { get; } = new("protected_game", "CPU control is unavailable for this protected game.");
        public static SessionCpuOutcome PriorityProtectedGame { get; } = new("protected_game", "Priority control is unavailable for this protected game.");
        public static SessionCpuOutcome CpuApplied { get; } = new("applied", "Temporary CPU configuration applied.");
        public static SessionCpuOutcome CpuAlreadyRestored { get; } = new("restored", "CPU configuration already matches the session baseline.");
        public static SessionCpuOutcome CpuRestored { get; } = new("restored", "CPU configuration restored.");
        public static SessionCpuOutcome PriorityApplied { get; } = new("applied", "Temporary process priority applied.");
        public static SessionCpuOutcome PriorityAlreadyRestored { get; } = new("restored", "Process priority already matches the session baseline.");
        public static SessionCpuOutcome PriorityRestored { get; } = new("restored", "Process priority restored.");
        public static SessionCpuOutcome CpuBenchmarkActive { get; } = new("benchmark_active", "CPU configuration cannot change while a benchmark is active.");
        public static SessionCpuOutcome PriorityBenchmarkActive { get; } = new("benchmark_active", "Process priority cannot change while a benchmark is active.");
    }

    /// <summary>The authoritative active game of a session, resolved for one mutation.</summary>
    private sealed record SessionCpuTarget(
        ISessionCpuControlBackend Backend,
        ActiveGameSnapshot Snapshot,
        SessionCpuOverrideState State);

    /// <summary>
    /// The single envelope for every session mutation: shutdown guard, non-queuing mutation gate,
    /// benchmark arbitration, then server-side resolution of the target and its session token.
    /// </summary>
    private SessionCpuMutationResult MutateSessionTarget(
        Guid sessionToken,
        SessionCpuOutcome benchmarkActive,
        Func<SessionCpuTarget, SessionCpuMutationResult> mutation)
    {
        if (!TryEnterOperation())
        {
            return Refused(SessionCpuOutcome.CoordinatorStopping);
        }

        try
        {
            if (!_mutationGate.Wait(0))
            {
                return Refused(SessionCpuOutcome.OperationInProgress);
            }

            IDisposable? benchmarkLease = null;
            try
            {
                if (_closing)
                {
                    return Refused(SessionCpuOutcome.CoordinatorStopping);
                }

                if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease))
                {
                    return Refused(benchmarkActive);
                }

                return ResolveSessionTarget(sessionToken, mutation);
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

    private SessionCpuMutationResult ResolveSessionTarget(Guid sessionToken, Func<SessionCpuTarget, SessionCpuMutationResult> mutation)
    {
        if (_activeGameMonitor is null || _sessionCpuBackend is null)
        {
            return Refused(SessionCpuOutcome.Unavailable);
        }

        ActiveGameSnapshot? snapshot = _activeGameMonitor.CurrentSnapshot;
        if (snapshot is null)
        {
            return Refused(SessionCpuOutcome.NoGame);
        }

        // Every caller holds a benchmark lease, so reconciliation is never deferred here.
        var target = new SessionCpuTarget(_sessionCpuBackend, snapshot, ReconcileSessionCpuState(snapshot)!);
        return target.State.Token == sessionToken
            ? mutation(target)
            : Refused(SessionCpuOutcome.StaleSession, target);
    }

    private SessionCpuMutationResult ApplyCpuSelection(SessionCpuTarget target, SessionCpuSelection selection)
    {
        var (backend, snapshot, state) = target;
        if (IsProtectedActiveGame(snapshot))
        {
            return Refused(SessionCpuOutcome.CpuProtectedGame, target);
        }

        if (!backend.IsValidSelection(selection.Mode, selection.Mask))
        {
            return Refused(SessionCpuOutcome.InvalidSelection);
        }

        if (backend.ResolveFreshIdentity(snapshot.Process) is null) return Refused(SessionCpuOutcome.TargetLost);

        lock (_sessionCpuLock)
        {
            if (state.Override is null)
            {
                SessionCpuSelection? baseline = backend.GetCurrentSelection(snapshot.Process.ProcessId);
                if (baseline is null)
                {
                    // Without a readable baseline a safe restore is impossible; fail closed.
                    return Refused(SessionCpuOutcome.CpuBaselineUnavailable);
                }

                state.Baseline = baseline;
            }
        }

        string applied = backend.ApplySelection(snapshot.Process, selection);
        if (!applied.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
        {
            _logger.Warn($"Session CPU override failed for '{snapshot.LibraryItem.DisplayName}': {applied}");
            return Refused(SessionCpuOutcome.CpuNotApplied);
        }

        lock (_sessionCpuLock)
        {
            state.Override = selection;
        }

        _logger.Info($"Temporary session CPU override applied to '{snapshot.LibraryItem.DisplayName}' ({selection.Mode}, mask 0x{selection.Mask:X}).");
        return Succeeded(SessionCpuOutcome.CpuApplied, target);
    }

    private SessionCpuMutationResult RestoreCpuSelection(SessionCpuTarget target)
    {
        var (backend, snapshot, state) = target;
        lock (_sessionCpuLock)
        {
            if (state.Override is null)
            {
                // Idempotent: nothing to restore.
                return Succeeded(SessionCpuOutcome.CpuAlreadyRestored, target);
            }

            if (IsProtectedActiveGame(snapshot))
            {
                return Refused(SessionCpuOutcome.CpuProtectedGame, target);
            }

            SessionCpuSelection baseline = state.Baseline ?? throw new InvalidOperationException("Session CPU override without a captured baseline.");

            if (backend.ResolveFreshIdentity(snapshot.Process) is null) return Refused(SessionCpuOutcome.TargetLost);

            string applied = backend.ApplySelection(snapshot.Process, baseline);
            if (!applied.StartsWith("OK", StringComparison.OrdinalIgnoreCase))
            {
                _logger.Warn($"Session CPU restore failed for '{snapshot.LibraryItem.DisplayName}': {applied}");
                return Refused(SessionCpuOutcome.CpuNotRestored);
            }

            state.Override = null;
        }

        _logger.Info($"Temporary session CPU override restored for '{snapshot.LibraryItem.DisplayName}'.");
        return Succeeded(SessionCpuOutcome.CpuRestored, target);
    }

    private SessionCpuMutationResult ApplyPriorityClass(SessionCpuTarget target, ProcessPriorityClass priority)
    {
        var (backend, snapshot, state) = target;
        if (IsProtectedActiveGame(snapshot))
        {
            return Refused(SessionCpuOutcome.PriorityProtectedGame, target);
        }

        if (backend.ResolveFreshIdentity(snapshot.Process) is null) return Refused(SessionCpuOutcome.TargetLost);

        lock (_sessionCpuLock)
        {
            state.PriorityBaseline ??= backend.GetCurrentPriority(snapshot.Process);
            if (state.PriorityBaseline is null)
            {
                return Refused(SessionCpuOutcome.PriorityBaselineUnavailable);
            }
        }

        if (!backend.ApplyPriority(snapshot.Process, priority))
        {
            _logger.Warn($"Session priority override failed for '{snapshot.LibraryItem.DisplayName}' (PID {snapshot.Process.ProcessId}, priority {priority}).");
            return Refused(SessionCpuOutcome.PriorityNotApplied);
        }

        lock (_sessionCpuLock)
        {
            state.PriorityOverride = priority;
        }

        _logger.Info($"Temporary session priority override applied to '{snapshot.LibraryItem.DisplayName}' ({priority}).");
        return Succeeded(SessionCpuOutcome.PriorityApplied, target);
    }

    private SessionCpuMutationResult RestorePriorityClass(SessionCpuTarget target)
    {
        var (backend, snapshot, state) = target;
        lock (_sessionCpuLock)
        {
            if (state.PriorityOverride is null)
            {
                return Succeeded(SessionCpuOutcome.PriorityAlreadyRestored, target);
            }

            if (IsProtectedActiveGame(snapshot))
            {
                return Refused(SessionCpuOutcome.PriorityProtectedGame, target);
            }

            if (backend.ResolveFreshIdentity(snapshot.Process) is null)
            {
                state.PriorityOverride = null;
                state.PriorityBaseline = null;
                return Refused(SessionCpuOutcome.TargetLost);
            }

            ProcessPriorityClass baseline = state.PriorityBaseline
                ?? throw new InvalidOperationException("Session priority override without a captured baseline.");

            // A priority changed by someone else since the override is left alone.
            if (backend.GetCurrentPriority(snapshot.Process) == state.PriorityOverride
                && !backend.ApplyPriority(snapshot.Process, baseline))
            {
                _logger.Warn($"Session priority restore failed for '{snapshot.LibraryItem.DisplayName}'.");
                return Refused(SessionCpuOutcome.PriorityNotRestored);
            }

            state.PriorityOverride = null;
        }

        _logger.Info($"Temporary session priority override restored for '{snapshot.LibraryItem.DisplayName}'.");
        return Succeeded(SessionCpuOutcome.PriorityRestored, target);
    }

    /// <summary>
    /// Observation-time reconciliation: when the authoritative active game ended or
    /// changed (different library item or process instance), any stale override state is
    /// discarded and a fresh opaque token is issued. No timer or watcher is involved.
    /// Returns null without a game, or while a priority restore has to wait for a benchmark.
    /// </summary>
    private SessionCpuOverrideState? ReconcileSessionCpuState(ActiveGameSnapshot? snapshot)
    {
        lock (_sessionCpuLock)
        {
            SessionCpuOverrideState? current = _sessionCpuState;
            if (IsSameSession(current, snapshot))
            {
                return current!;
            }

            if (current is not null && !TryRestoreEndedSession(current)) return null;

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
            return _sessionCpuState;
        }
    }

    private static bool IsSameSession(SessionCpuOverrideState? current, ActiveGameSnapshot? snapshot)
    {
        if ((current, snapshot) is not ({ } state, { } game)) return false;

        return string.Equals(state.LibraryItemId, game.LibraryItem.Id, StringComparison.OrdinalIgnoreCase)
            && state.Identity.IsSameInstance(game.Process);
    }

    /// <summary>
    /// Restoring is a process mutation, so it needs a benchmark lease even when an observation
    /// triggers it. False keeps the old state for a later attempt.
    /// </summary>
    private bool TryRestoreEndedSession(SessionCpuOverrideState state)
    {
        if (state.PriorityOverride is null) return true;

        IDisposable? benchmarkLease = null;
        if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease)) return false;

        using (benchmarkLease)
        {
            RestorePriorityIfStillOverridden(state);
        }

        return true;
    }

    /// <summary>Puts the priority override back when the session optimization session is stopped.</summary>
    private void EndSessionPriorityOverride()
    {
        lock (_sessionCpuLock)
        {
            if (_sessionCpuState is not { } state) return;
            if (RestorePriorityIfStillOverridden(state) && !PriorityStillOverridden(state))
            {
                state.PriorityOverride = null;
            }
        }
    }

    private bool PriorityStillOverridden(SessionCpuOverrideState state) =>
        state.PriorityOverride != state.PriorityBaseline
        && _sessionCpuBackend?.GetCurrentPriority(state.Identity) == state.PriorityOverride;

    /// <summary>True while the overridden game instance is still running with a recorded override.</summary>
    private bool HasSessionCpuOverride()
    {
        lock (_sessionCpuLock)
        {
            return _sessionCpuState is { } state
                && (state.Override is not null || state.PriorityOverride is not null)
                && _sessionCpuBackend?.ResolveFreshIdentity(state.Identity) is not null;
        }
    }

    /// <summary>Puts the captured CPU selection back while the same game instance is still running.</summary>
    private void EndSessionSelectionOverride()
    {
        lock (_sessionCpuLock)
        {
            if (_sessionCpuState is not { Override: not null, Baseline: { } baseline } state) return;
            if (_sessionCpuBackend?.ResolveFreshIdentity(state.Identity) is null) return;

            if (_sessionCpuBackend.ApplySelection(state.Identity, baseline).StartsWith("OK", StringComparison.OrdinalIgnoreCase))
            {
                state.Override = null;
            }
        }
    }

    /// <summary>
    /// Restores the baseline only while the process still carries the overriding priority. The
    /// backend revalidates identity. Returns false when there was no override to consider.
    /// </summary>
    private bool RestorePriorityIfStillOverridden(SessionCpuOverrideState state)
    {
        if (_sessionCpuBackend is null || (state.PriorityOverride, state.PriorityBaseline) is not ({ } overridden, { } baseline))
        {
            return false;
        }

        if (_sessionCpuBackend.GetCurrentPriority(state.Identity) == overridden)
        {
            _sessionCpuBackend.ApplyPriority(state.Identity, baseline);
        }

        return true;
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

    private SessionCpuMutationResult Succeeded(SessionCpuOutcome outcome, SessionCpuTarget target) =>
        Refused(outcome, target) with { Success = true };

    private SessionCpuMutationResult Refused(SessionCpuOutcome outcome, SessionCpuTarget target) =>
        Refused(outcome) with { State = BuildSessionCpuState(target.State, target.Snapshot) };

    private static SessionCpuMutationResult Refused(SessionCpuOutcome outcome) => new()
    {
        Success = false,
        ErrorCode = outcome.Code,
        Message = outcome.Message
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
}
