using FrameHub.Core.Logging;
using FrameHub.Core.Services;

namespace FrameHub.App.Services;

/// <summary>
/// Lets the window close only once the session was given back. After a failed restore an exit needs
/// the user's consent (the journal stays for the next start) and a restart is refused.
/// Used from the UI thread only.
/// </summary>
internal sealed class SessionCloseGate(Func<Task<SessionOptimizationRestoreResult>> endSession, Action cancelClose)
{
    /// <summary>A request is being decided, or FrameHub is already closing.</summary>
    private bool _busy;

    public Task<bool> MayExitAsync(Func<SessionOptimizationRestoreResult, bool> exitAnyway) => PassAsync(exitAnyway);

    public Task<bool> MayRestartAsync(Action<SessionOptimizationRestoreResult> refused) => PassAsync(failure =>
    {
        refused(failure);
        return false;
    });

    /// <summary>The administrator restart, which ends this process without the normal shutdown.</summary>
    public async Task RestartElevatedAsync(SettingsService settings, Action<SessionOptimizationRestoreResult> refused)
    {
        if (settings.IsRunAsAdmin() || !await MayRestartAsync(refused)) return;

        // Returns only when the elevated instance did not start, for example a declined prompt.
        settings.RestartAsAdmin();
        Reopen();
    }

    /// <summary>The close did not happen after all, so FrameHub works normally again.</summary>
    public void Reopen()
    {
        _busy = false;
        cancelClose();
    }

    /// <summary>Requests are ignored while one is being decided and once closing was allowed.</summary>
    private async Task<bool> PassAsync(Func<SessionOptimizationRestoreResult, bool> continueAfterFailure)
    {
        if (_busy) return false;
        _busy = true;
        bool pass = false;
        try
        {
            SessionOptimizationRestoreResult result = await EndSessionSafelyAsync();
            pass = result.Success || continueAfterFailure(result);
            if (!pass) cancelClose();
            return pass;
        }
        finally
        {
            _busy = pass;
        }
    }

    private async Task<SessionOptimizationRestoreResult> EndSessionSafelyAsync()
    {
        try
        {
            return await endSession();
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Error($"Failed to restore the session before closing: {ex.Message}", ex);
            return new SessionOptimizationRestoreResult { Success = false, ErrorCode = "restore_failed" };
        }
    }
}
