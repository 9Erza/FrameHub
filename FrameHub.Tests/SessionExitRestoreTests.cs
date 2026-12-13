using FrameHub.App.Services;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Models.SessionOptimization;
using FrameHub.Core.Services.Library;
using FrameHub.Core.Services.SessionOptimization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>What the coordinator gives back when the application exits.</summary>
[TestClass]
public sealed class SessionExitRestoreTests
{
    private string _tempDir = null!;
    private string _statePath = null!;

    [TestInitialize]
    public void Initialize()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "FrameHubExitRestoreTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _statePath = Path.Combine(_tempDir, "active_session.json");
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
    }

    [TestMethod]
    public async Task Exit_ResumesTheSessionThisRunStarted()
    {
        int resumed = await ShutdownWithActiveSessionAsync(restoreOwnedChanges: true);

        Assert.AreEqual(1, resumed);
        Assert.IsFalse(File.Exists(_statePath));
    }

    [TestMethod]
    public async Task Exit_LeavesAJournalFromAnEarlierRunForTheUser()
    {
        Assert.IsTrue(new SessionStateService(_statePath).Save(new ActiveSessionState
        {
            IsActive = true,
            RecoveryPhase = SessionRecoveryPhase.Active,
            SuspendedProcesses = [Record()]
        }));
        string before = File.ReadAllText(_statePath);
        var processes = new RecordingSuspendService();
        SessionOptimizationCoordinator coordinator = CreateCoordinator(processes);

        Assert.IsTrue(await coordinator.ShutdownAsync(restoreOwnedChanges: true));

        Assert.AreEqual(0, processes.ResumeCalls);
        Assert.AreEqual(before, File.ReadAllText(_statePath));
    }

    [TestMethod]
    public async Task ShutdownWithoutExit_KeepsTheSession()
    {
        int resumed = await ShutdownWithActiveSessionAsync(restoreOwnedChanges: false);

        Assert.AreEqual(0, resumed);
        Assert.IsTrue(File.Exists(_statePath));
    }

    [TestMethod]
    public async Task Close_ResumesTheSessionAndRefusesNewOnesUntilCancelled()
    {
        var processes = new RecordingSuspendService();
        SessionOptimizationCoordinator coordinator = CreateCoordinator(processes);
        Assert.IsTrue((await coordinator.StartSessionAsync("Manual", Game())).Success);

        Assert.IsTrue(coordinator.EndForClose(TimeSpan.FromSeconds(1)).Success);

        Assert.AreEqual(1, processes.ResumeCalls);
        Assert.IsFalse(File.Exists(_statePath));
        Assert.AreEqual("coordinator_stopping", (await coordinator.StartSessionAsync("Auto", Game())).ErrorCode);
        coordinator.CancelClose();
        Assert.IsTrue((await coordinator.StartSessionAsync("Manual", Game())).Success);
    }

    [TestMethod]
    public async Task Close_KeepsTheJournalWhenAProcessCannotBeResumed_AndTheNextRunCanRecover()
    {
        var processes = new RecordingSuspendService { ResumeFails = true };
        SessionOptimizationCoordinator coordinator = CreateCoordinator(processes);
        Assert.IsTrue((await coordinator.StartSessionAsync("Manual", Game())).Success);

        Assert.IsFalse(coordinator.EndForClose(TimeSpan.FromSeconds(1)).Success);
        Assert.IsTrue(coordinator.IsSessionActive);
        Assert.IsTrue(await coordinator.ShutdownAsync(restoreOwnedChanges: true));

        Assert.IsTrue(File.Exists(_statePath));
        SessionOptimizationCoordinator nextRun = CreateCoordinator(new RecordingSuspendService());
        Assert.IsTrue(nextRun.IsSessionActive);
        Assert.IsFalse(nextRun.OwnsActiveSession);
        Assert.AreEqual("already_active", (await nextRun.StartSessionAsync("Auto", Game())).ErrorCode);
    }

    [TestMethod]
    public async Task ExitAfterAFailedRestore_LeavesTheJournalExactlyAsTheAttemptLeftIt()
    {
        var processes = new RecordingSuspendService { ResumeFails = true };
        SessionOptimizationCoordinator coordinator = CreateCoordinator(processes);
        Assert.IsTrue((await coordinator.StartSessionAsync("Manual", Game())).Success);
        Assert.IsFalse(coordinator.EndForClose(TimeSpan.FromSeconds(1)).Success);
        string journal = File.ReadAllText(_statePath);
        processes.ProcessGone = true;

        Assert.IsTrue(await coordinator.ShutdownAsync(restoreOwnedChanges: true));

        Assert.AreEqual(journal, File.ReadAllText(_statePath));
    }

    [TestMethod]
    public async Task AfterACancelledClose_RestoreCanBeRetriedAndNoNewSessionStarts()
    {
        var processes = new RecordingSuspendService { ResumeFails = true };
        SessionOptimizationCoordinator coordinator = CreateCoordinator(processes);
        Assert.IsTrue((await coordinator.StartSessionAsync("Manual", Game())).Success);
        Assert.IsFalse(coordinator.EndForClose(TimeSpan.FromSeconds(1)).Success);
        coordinator.CancelClose();

        Assert.AreEqual("already_active", (await coordinator.StartSessionAsync("Auto", Game())).ErrorCode);
        Assert.IsFalse((await coordinator.StopSessionAsync()).Success);
        processes.ProcessGone = true;
        Assert.IsTrue((await coordinator.StopSessionAsync()).Success);
        Assert.IsFalse(File.Exists(_statePath));
    }

    [TestMethod]
    public async Task CrashWithoutShutdown_LeavesASessionTheNextRunCanStillSee()
    {
        SessionOptimizationCoordinator crashed = CreateCoordinator(new RecordingSuspendService());
        Assert.IsTrue((await crashed.StartSessionAsync("Manual", Game())).Success);

        var processes = new RecordingSuspendService();
        SessionOptimizationCoordinator nextRun = CreateCoordinator(processes);

        Assert.IsTrue(nextRun.IsSessionActive);
        Assert.IsTrue(nextRun.EndForClose(TimeSpan.FromSeconds(1)).Success);
        Assert.AreEqual(0, processes.ResumeCalls);
        Assert.IsTrue(File.Exists(_statePath));
    }

    /// <summary>Starts a session, shuts the coordinator down and reports how many resumes followed.</summary>
    private async Task<int> ShutdownWithActiveSessionAsync(bool restoreOwnedChanges)
    {
        var processes = new RecordingSuspendService();
        SessionOptimizationCoordinator coordinator = CreateCoordinator(processes);
        Assert.IsTrue((await coordinator.StartSessionAsync("Manual", Game())).Success);
        Assert.IsTrue(await coordinator.ShutdownAsync(restoreOwnedChanges: restoreOwnedChanges));
        return processes.ResumeCalls;
    }

    private SessionOptimizationCoordinator CreateCoordinator(ProcessSuspendService processes) => new(
        stateService: new SessionStateService(_statePath),
        settingsService: new SessionOptimizationSettingsService(Path.Combine(_tempDir, "session_optimization.json")),
        suspendService: processes,
        libraryService: new LibraryService(Path.Combine(_tempDir, "library.json")));

    private static LibraryItem Game() => new()
    {
        Id = "game-1",
        DisplayName = "Game One",
        ProcessName = "game.exe",
        Type = LibraryItemType.Game,
        IsEnabled = true
    };

    private static SuspendedProcessRecord Record() => new()
    {
        ProcessId = 4242,
        ProcessName = "background",
        ProcessStartTimeUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    private sealed class RecordingSuspendService : ProcessSuspendService
    {
        public int ResumeCalls { get; private set; }
        public bool ResumeFails { get; init; }
        public bool ProcessGone { get; set; }

        public override Task<SessionProcessSnapshot> CaptureProcessSnapshotAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new SessionProcessSnapshot());

        public override IReadOnlyList<SuspendCandidate> BuildCandidates(
            SessionProcessSnapshot snapshot,
            IEnumerable<BackgroundProcessRule> enabledRules,
            IEnumerable<string> customProcessNames,
            IEnumerable<string> protectedProcessNames) =>
            [new SuspendCandidate { ProcessId = Record().ProcessId, ProcessName = Record().ProcessName, ProcessStartTimeUtc = Record().ProcessStartTimeUtc }];

        public override SessionActionResult SuspendProcesses(IEnumerable<SuspendCandidate> candidates) =>
            new() { SuccessCount = 1, Records = [Record()] };

        /// <summary>An ambiguous record stays until the process is gone; the real table is never read.</summary>
        public override SessionActionResult ResolveProcessesWithoutResume(IEnumerable<SuspendedProcessRecord> records) =>
            ProcessGone
                ? new() { SuccessCount = records.Count(), Records = records.ToList() }
                : new() { FailedCount = records.Count() };

        public override SessionActionResult ResumeProcesses(IEnumerable<SuspendedProcessRecord> records)
        {
            ResumeCalls++;
            if (ResumeFails) return new SessionActionResult { FailedCount = 1 };
            return new SessionActionResult { SuccessCount = 1, Records = records.ToList() };
        }
    }
}
