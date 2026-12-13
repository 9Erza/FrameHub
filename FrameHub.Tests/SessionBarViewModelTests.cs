using System.Reflection;
using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Models.SessionOptimization;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Benchmarking;
using FrameHub.Core.Services.Library;
using FrameHub.Core.Services.SessionOptimization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>
/// The session bar is the one place to start and restore a session, so every state is pinned here:
/// what it says, whether the action is available and which owner the action calls. Start and restore
/// are fakes; nothing is launched or suspended.
/// </summary>
[TestClass]
public sealed class SessionBarViewModelTests
{
    private string _directory = null!;
    private SessionOptimizationCoordinator _coordinator = null!;
    private FakeBenchmark _benchmark = null!;
    private LocalizationService _localization = null!;
    private Func<LibraryItem, Task<GamingQuickActionResult>> _start = null!;
    private Func<Task<SessionOptimizationRestoreResult>> _restore = null!;
    private int _startCalls;
    private int _restoreCalls;
    private bool _armed;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "FrameHub.SessionBarTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _coordinator = new SessionOptimizationCoordinator(
            stateService: new SessionStateService(Path.Combine(_directory, "active_session.json")),
            settingsService: new SessionOptimizationSettingsService(Path.Combine(_directory, "session.json")),
            libraryService: new LibraryService(Path.Combine(_directory, "library.json")));
        _benchmark = new FakeBenchmark();
        _localization = new LocalizationService(new SettingsService(Path.Combine(_directory, "settings.json")));
        _localization.SetLanguage("en");
        _start = _ => Task.FromResult(new GamingQuickActionResult { Success = true });
        _restore = () => Task.FromResult(new SessionOptimizationRestoreResult { Success = true, ResumedCount = 3 });
    }

    [TestCleanup]
    public void Cleanup()
    {
        _coordinator.Dispose();
        try { Directory.Delete(_directory, recursive: true); } catch (IOException) { }
    }

    [TestMethod]
    public void WithoutAGame_TheActionIsUnavailable()
    {
        using var bar = CreateBar(withGame: false);

        Assert.AreEqual(
            new Shown(SessionBarState.NoGame, "Session idle", "Pick a game to start", "Launch and optimize", Enabled: false),
            Read(bar));
        Assert.AreEqual("No game selected", bar.GameName);
        Assert.IsFalse(bar.CanChangeGame);
    }

    [TestMethod]
    public void Idle_OffersToLaunchTheChosenGame()
    {
        using var bar = CreateBar();

        Assert.AreEqual(
            new Shown(SessionBarState.Idle, "Session idle", "0 suspended processes", "Launch and optimize", Enabled: true),
            Read(bar));
        Assert.AreEqual("Game One", bar.GameName);
        Assert.IsTrue(bar.CanChangeGame);
        Assert.IsFalse(bar.ShowSessionList);
    }

    [TestMethod]
    public void Armed_SaysItWaitsForTheGame()
    {
        _armed = true;
        using var bar = CreateBar();

        Assert.AreEqual(
            new Shown(SessionBarState.Armed, "Automatic session", "Waiting for a game to start · 0 suspended processes", "Launch and optimize", Enabled: true),
            Read(bar));
    }

    [TestMethod]
    public async Task Starting_DisablesTheAction_ThenShowsTheActiveSession()
    {
        var pending = new TaskCompletionSource<GamingQuickActionResult>();
        using var bar = CreateBar();
        _start = _ =>
        {
            _startCalls++;
            return pending.Task;
        };

        bar.ActionCommand.Execute(null);

        Assert.AreEqual(
            new Shown(SessionBarState.Starting, "Starting", "Suspending background apps…", "Starting…", Enabled: false),
            Read(bar));
        Assert.IsFalse(bar.CanChangeGame);
        Assert.IsFalse(bar.ActionCommand.CanExecute(null));

        SetSession(ActiveSession(suspended: 2));
        pending.SetResult(new GamingQuickActionResult { Success = true });
        await WaitFor(() => bar.State == SessionBarState.Active);

        Assert.AreEqual(1, _startCalls);
        Assert.AreEqual(
            new Shown(SessionBarState.Active, "Session active", "2 suspended processes", "Restore session", Enabled: true),
            Read(bar));
        Assert.AreEqual("This session’s game", bar.GameCaption);
        Assert.IsFalse(bar.CanChangeGame);
        Assert.IsTrue(bar.ShowSessionList);
    }

    [TestMethod]
    public async Task StartFailure_IsNamedAndCanBeRetried()
    {
        _start = _ => Task.FromResult(new GamingQuickActionResult
        {
            Success = false,
            Launched = true,
            Stage = "SessionStart",
            ErrorCode = "no_candidates"
        });
        using var bar = CreateBar();

        bar.ActionCommand.Execute(null);
        await WaitFor(() => bar.State == SessionBarState.StartFailed);

        Assert.AreEqual("Session could not be started", bar.Headline);
        StringAssert.StartsWith(bar.Detail, "Game One launched. Nothing eligible to suspend");
        Assert.IsTrue(bar.IsActionEnabled);
        Assert.IsFalse(bar.IsRestoreAction);
    }

    [TestMethod]
    public async Task StartThatThrows_IsReportedInsteadOfEscaping()
    {
        _start = _ => throw new InvalidOperationException("boom");
        using var bar = CreateBar();

        bar.ActionCommand.Execute(null);
        await WaitFor(() => bar.State == SessionBarState.StartFailed);

        Assert.AreEqual("The action failed. Details are in the log.", bar.Detail);
    }

    [TestMethod]
    public async Task Restore_ReturnsToIdleAndReportsTheResumedCount()
    {
        using var bar = CreateBar();
        SetSession(ActiveSession(suspended: 3));
        _restore = () =>
        {
            _restoreCalls++;
            SetSession(null);
            return Task.FromResult(new SessionOptimizationRestoreResult { Success = true, ResumedCount = 3 });
        };

        bar.ActionCommand.Execute(null);
        await WaitFor(() => bar.State == SessionBarState.Idle);

        Assert.AreEqual(1, _restoreCalls);
        Assert.AreEqual(0, _startCalls);
        Assert.AreEqual("Session restored. 3 process(es) resumed.", bar.Detail);
    }

    [TestMethod]
    public void Restoring_DisablesTheAction()
    {
        using var bar = CreateBar();
        SetSession(ActiveSession(suspended: 1));
        _restore = () => new TaskCompletionSource<SessionOptimizationRestoreResult>().Task;

        bar.ActionCommand.Execute(null);

        Assert.AreEqual(
            new Shown(SessionBarState.Restoring, "Restoring", "Resuming suspended processes…", "Restoring…", Enabled: false),
            Read(bar));
    }

    [TestMethod]
    public async Task RestoreRefusal_KeepsTheSessionAndSaysWhy()
    {
        using var bar = CreateBar();
        SetSession(ActiveSession(suspended: 1));
        _restore = () => Task.FromResult(new SessionOptimizationRestoreResult { Success = false, ErrorCode = "operation_in_progress" });

        bar.ActionCommand.Execute(null);
        await WaitFor(() => bar.Detail == "Another session action is already in progress.");

        Assert.AreEqual(SessionBarState.Active, bar.State);
        Assert.IsTrue(bar.IsActionEnabled, "A refused restore must stay reachable.");
    }

    [TestMethod]
    public void ActiveDuringABenchmark_HoldsRestoreUntilTheCaptureEnds()
    {
        using var bar = CreateBar();
        SetSession(ActiveSession(suspended: 4));
        _benchmark.SetActive(true);

        Assert.AreEqual(
            new Shown(SessionBarState.ActiveBenchmark, "Session active · benchmark running", "4 suspended processes · You can restore after the capture", "Restore session", Enabled: false),
            Read(bar));

        _benchmark.SetActive(false);

        Assert.AreEqual(SessionBarState.Active, bar.State);
        Assert.IsTrue(bar.IsActionEnabled);
    }

    [TestMethod]
    public void BenchmarkWithoutASession_BlocksLaunching()
    {
        using var bar = CreateBar();
        _benchmark.SetActive(true);

        Assert.AreEqual(
            new Shown(SessionBarState.Benchmark, "Benchmark running", "“Launch and optimize” returns when the capture ends", "Launch and optimize", Enabled: false),
            Read(bar));
    }

    [TestMethod]
    public void Recovery_CountsEveryProcessStillOwedAResume()
    {
        using var bar = CreateBar();
        ActiveSessionState state = ActiveSession(suspended: 1);
        state.IsRecoveryPending = true;
        state.PendingResume = Record(900);
        state.AmbiguousProcesses.Add(Record(901));
        SetSession(state);

        Assert.AreEqual(
            new Shown(SessionBarState.Recovery, "Restore required", "3 processes still suspended", "Restore session", Enabled: true),
            Read(bar));
        Assert.IsTrue(bar.ShowSessionList);
        Assert.IsFalse(bar.CanChangeGame);

        _benchmark.SetActive(true);
        Assert.IsFalse(bar.IsActionEnabled, "The coordinator refuses to restore during a capture.");
        StringAssert.EndsWith(bar.Detail, "You can restore after the capture");
    }

    [TestMethod]
    public void PolishCounts_UseTheThreePluralForms()
    {
        _localization.SetLanguage("pl");
        using var bar = CreateBar();

        foreach (var (count, expected) in new[]
        {
            (1, "1 wstrzymany proces"), (3, "3 wstrzymane procesy"), (5, "5 wstrzymanych procesów"),
            (12, "12 wstrzymanych procesów"), (23, "23 wstrzymane procesy"), (29, "29 wstrzymanych procesów")
        })
        {
            SetSession(ActiveSession(count));
            Assert.AreEqual(expected, bar.Detail);
        }
    }

    [TestMethod]
    public void ShowList_OpensTheSessionPage()
    {
        using var bar = CreateBar();
        string? target = null;
        bar.NavigationRequested = key => target = key;

        bar.ShowListCommand.Execute(null);

        Assert.AreEqual("Session", target);
    }

    [TestMethod]
    public void Dispose_StopsFollowingTheSessionAndBenchmarkOwners()
    {
        var bar = CreateBar();
        int changes = 0;
        bar.PropertyChanged += (_, _) => changes++;

        bar.Dispose();
        SetSession(ActiveSession(suspended: 1));
        _benchmark.SetActive(true);

        Assert.AreEqual(0, changes);
    }

    private SessionBarViewModel CreateBar(bool withGame = true)
    {
        if (withGame)
        {
            new LibraryService(Path.Combine(_directory, "library.json")).SaveItems(
            [
                new LibraryItem
                {
                    Id = "game-1",
                    DisplayName = "Game One",
                    ProcessName = "game-one-not-running",
                    Type = LibraryItemType.Game,
                    IsEnabled = true
                }
            ]);
        }

        var sources = new SessionBarSources(
            _coordinator,
            _benchmark,
            new ProcessScannerService(new ProcessService()),
            game => _start(game),
            () => _restore());
        return new SessionBarViewModel(_localization, sources, () => _armed);
    }

    private sealed record Shown(SessionBarState State, string Headline, string Detail, string Action, bool Enabled);

    private static Shown Read(SessionBarViewModel bar) =>
        new(bar.State, bar.Headline, bar.Detail, bar.ActionText, bar.IsActionEnabled);

    private void SetSession(ActiveSessionState? state) => typeof(SessionOptimizationCoordinator)
        .GetProperty("ActiveSession", BindingFlags.Public | BindingFlags.Instance)!
        .GetSetMethod(true)!
        .Invoke(_coordinator, [state]);

    private static ActiveSessionState ActiveSession(int suspended) => new()
    {
        IsActive = true,
        GameId = "game-1",
        GameName = "Game One",
        SuspendedProcesses = Enumerable.Range(1, suspended).Select(Record).ToList()
    };

    private static SuspendedProcessRecord Record(int id) => new() { ProcessId = id, ProcessName = "background.exe" };

    private static async Task WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.IsTrue(DateTime.UtcNow < deadline, "The session bar did not reach the expected state.");
            await Task.Delay(10);
        }
    }

    private sealed class FakeBenchmark : IBenchmarkCaptureCoordinator
    {
        private bool _active;

        public event EventHandler<BenchmarkCaptureStateSnapshot>? StateChanged;
        public BenchmarkCaptureStateSnapshot CurrentState => null!;
        public bool IsActive => _active;

        public void SetActive(bool active)
        {
            _active = active;
            StateChanged?.Invoke(this, null!);
        }

        public BenchmarkCaptureStartHandle TryStartCapture(BenchmarkCaptureRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<BenchmarkCaptureOutcome> StartCaptureAsync(BenchmarkCaptureRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
