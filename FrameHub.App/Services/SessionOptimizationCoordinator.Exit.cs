using FrameHub.Core.Services.SessionOptimization;

namespace FrameHub.App.Services;

/// <summary>Giving back what this run changed before the application goes away.</summary>
public sealed partial class SessionOptimizationCoordinator
{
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
            EndSessionCpuOverride();
            if (!OwnsActiveSession) return;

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

    /// <summary>Restores temporary priority and CPU selection of the active game under one benchmark lease.</summary>
    private void EndSessionCpuOverride()
    {
        IDisposable? benchmarkLease = null;
        if (_benchmarkArbiter != null && !_benchmarkArbiter.TryAcquireExternalMutation(out benchmarkLease)) return;

        using (benchmarkLease)
        {
            EndSessionPriorityOverride();
            EndSessionSelectionOverride();
        }
    }
}
