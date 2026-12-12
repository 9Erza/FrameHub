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

        public override SessionActionResult ResumeProcesses(IEnumerable<SuspendedProcessRecord> records)
        {
            ResumeCalls++;
            return new SessionActionResult { SuccessCount = 1, Records = records.ToList() };
        }
    }
}
