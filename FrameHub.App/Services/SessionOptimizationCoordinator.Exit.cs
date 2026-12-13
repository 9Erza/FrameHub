using FrameHub.Core.Services.SessionOptimization;

namespace FrameHub.App.Services;

/// <summary>Giving back what this run changed before the application goes away.</summary>
public sealed partial class SessionOptimizationCoordinator
{
    /// <summary>Set while the application is closing: nothing new may be changed that would outlive it.</summary>
    private volatile bool _closing;

    /// <summary>Set when closing tried to restore the session and failed: the teardown leaves the journal as it is.</summary>
    private volatile bool _closeRestoreFailed;

    /// <summary>True when this run holds a session or a temporary override that closing has to give back.</summary>
    public bool HasChangesToRestore => OwnsActiveSession || HasSessionCpuOverride();

    /// <summary>
    /// Gives back what this run changed while the application can still report a failure. Session
    /// starts and CPU changes are refused from here until <see cref="CancelClose"/>. After a failure
    /// the journal and the session stay pending.
    /// </summary>
    public SessionOptimizationRestoreResult EndForClose(TimeSpan operationTimeout)
    {
        _closing = true;
        if (!TryEnterOperation()) return CoordinatorStoppingRestoreResult();

        try
        {
            // An operation in flight finishes first; it may still be recording what to restore.
            if (!_mutationGate.Wait(operationTimeout))
            {
                return NotRestored("operation_in_progress", "Another session optimization operation is in progress.");
            }
            _mutationGate.Release();

            // A CPU setting that cannot be put back must not keep processes suspended.
            bool cpuRestored = EndSessionCpuOverride();
            SessionOptimizationRestoreResult session = OwnsActiveSession
                ? RestoreActiveSession()
                : new SessionOptimizationRestoreResult { Success = true, ErrorCode = "nothing_to_restore" };
            _closeRestoreFailed = !session.Success;
            if (cpuRestored || !session.Success) return session;

            return NotRestored("cpu_override_not_restored", "The temporary CPU configuration of the game could not be restored.");
        }
        finally
        {
            ExitOperation();
        }
    }

    /// <summary>The application stays open after all.</summary>
    public void CancelClose()
    {
        _closing = false;
        _closeRestoreFailed = false;
    }

    private static SessionOptimizationRestoreResult NotRestored(string code, string message) =>
        new() { Success = false, ErrorCode = code, Message = message };

    /// <summary>
    /// True while the active session was started by this run. A journal loaded from an earlier run
    /// cannot prove who suspended the processes, so nothing restores it without the user.
    /// </summary>
    public bool OwnsActiveSession => !_loadedStateRequiresConservativeRecovery && IsSessionActive;

    /// <summary>
    /// Runs after operations have drained. The next run could not resume these processes and has no
    /// record of temporary CPU overrides, so this is the last point where they can be put back.
    /// </summary>
    private void RestoreOwnedChanges()
    {
        try
        {
            if (!EndSessionCpuOverride())
            {
                _logger.Warn("The temporary CPU configuration could not be restored before exit.");
            }
            if (!OwnsActiveSession || _closeRestoreFailed) return;

            SessionOptimizationRestoreResult result = RestoreActiveSession();
            if (!result.Success)
            {
                _logger.Warn($"The session could not be restored before exit ({result.ErrorCode}); recovery stays pending.");
            }
        }
        catch (Exception ex)
        {
            _logger.Error($"Failed to restore session changes before exit: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Restores temporary priority and CPU selection of the active game under one benchmark lease.
    /// False when the running game still carries an override.
    /// </summary>
    private bool EndSessionCpuOverride()
    {
        if (!HasSessionCpuOverride()) return true;

        IDisposable? benchmarkLease = null;
        if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease)) return false;

        using (benchmarkLease)
        {
            EndSessionPriorityOverride();
            EndSessionSelectionOverride();
        }

        return !HasSessionCpuOverride();
    }
}
