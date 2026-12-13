using FrameHub.App.Services;
using FrameHub.Core.Models.SessionOptimization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>When the window may close, given how the restore went.</summary>
[TestClass]
public sealed class SessionCloseGateTests
{
    private int _cancelled;
    private int _asked;

    [TestMethod]
    public async Task RestoredSession_AllowsExitAndRestartWithoutAsking()
    {
        Assert.IsTrue(await Gate(success: true).MayExitAsync(_ => { _asked++; return false; }));
        Assert.IsTrue(await Gate(success: true).MayRestartAsync(_ => _asked++));
        Assert.AreEqual(0, _asked);
        Assert.AreEqual(0, _cancelled);
    }

    [TestMethod]
    public async Task FailedRestore_NeverRestartsAndReportsTheFailure()
    {
        SessionCloseGate gate = Gate(success: false);

        Assert.IsFalse(await gate.MayRestartAsync(_ => _asked++));
        Assert.AreEqual(1, _asked);
        Assert.AreEqual(1, _cancelled);
    }

    [TestMethod]
    public async Task FailedRestore_ExitsOnlyWithConsent()
    {
        SessionCloseGate gate = Gate(success: false);

        Assert.IsFalse(await gate.MayExitAsync(_ => false));
        Assert.AreEqual(1, _cancelled);
        Assert.IsTrue(await gate.MayExitAsync(_ => true));
    }

    [TestMethod]
    public async Task ExceptionFromTheRestore_CountsAsAFailure()
    {
        var gate = new SessionCloseGate(() => throw new IOException("disk"), () => _cancelled++);

        Assert.IsFalse(await gate.MayRestartAsync(_ => _asked++));
        Assert.AreEqual(1, _asked);
    }

    [TestMethod]
    public async Task SecondRequest_IsIgnoredWhileTheFirstIsRestoring()
    {
        var restore = new TaskCompletionSource<SessionOptimizationRestoreResult>();
        var gate = new SessionCloseGate(() => restore.Task, () => _cancelled++);

        Task<bool> first = gate.MayExitAsync(_ => false);
        Assert.IsFalse(await gate.MayRestartAsync(_ => _asked++));
        restore.SetResult(new SessionOptimizationRestoreResult { Success = true });

        Assert.IsTrue(await first);
        Assert.AreEqual(0, _asked);
        Assert.AreEqual(0, _cancelled);
    }

    [TestMethod]
    public async Task OnceClosing_FurtherRequestsAreIgnoredUntilReopened()
    {
        SessionCloseGate gate = Gate(success: true);
        Assert.IsTrue(await gate.MayExitAsync(_ => false));

        Assert.IsFalse(await gate.MayRestartAsync(_ => _asked++));

        gate.Reopen();
        Assert.AreEqual(1, _cancelled);
        Assert.IsTrue(await gate.MayRestartAsync(_ => _asked++));
    }

    [TestMethod]
    public async Task AdministratorRestart_RunsOnlyAfterTheSessionWasRestored()
    {
        int elevated = 0;

        await Gate(success: false).RestartElevatedAsync(false, () => elevated++, _ => _asked++);
        Assert.AreEqual(0, elevated);
        Assert.AreEqual(1, _asked);

        await Gate(success: true).RestartElevatedAsync(false, () => elevated++, _ => _asked++);
        await Gate(success: true).RestartElevatedAsync(true, () => elevated++, _ => _asked++);
        Assert.AreEqual(1, elevated);
    }

    private SessionCloseGate Gate(bool success) => new(
        () => Task.FromResult(new SessionOptimizationRestoreResult { Success = success }),
        () => _cancelled++);
}
