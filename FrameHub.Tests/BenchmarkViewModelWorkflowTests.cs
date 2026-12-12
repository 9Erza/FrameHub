using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services.Benchmarking;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.Core.Models;
using FrameHub.Core.Services;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using FrameHub.App.Views;
using FrameHub.App.ViewModels.Benchmark;

namespace FrameHub.Tests;

[TestClass]
public sealed class BenchmarkViewModelWorkflowTests
{
    private string _root = null!;
    private readonly List<BenchmarkViewModel> _liveVms = [];
    [TestInitialize] public void Initialize() => _root = Path.Combine(Path.GetTempPath(), "FrameHubVmTests", Guid.NewGuid().ToString("N"));
    [TestCleanup]
    public async Task Cleanup()
    {
        // Deterministic P2-B handshake: drain every tracked file-bearing
        // background read (history refresh / result load, including work
        // cascaded by auto-selection) BEFORE deleting the store directory.
        // A stuck drain fails loudly via TimeoutException — never a retry,
        // never a swallowed IOException.
        foreach (BenchmarkViewModel vm in _liveVms) await vm.WaitForBackgroundWorkAsync(TimeSpan.FromSeconds(30));
        _liveVms.Clear();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [TestMethod]
    public async Task InitialRefresh_AutoSelectsExactlyOneRunningGameAndEnablesStart()
    {
        using BenchmarkViewModel vm = Create(BackendMode.Success, out _);
        Assert.AreEqual(FrameHub.App.ViewModels.Benchmark.BenchmarkUiState.Idle, vm.State);
        await vm.RefreshGamesAsync();
        Assert.AreEqual("Game", vm.SelectedGame!.DisplayName);
        Assert.IsTrue(vm.CanStart);
    }

    [TestMethod]
    public async Task SuccessfulCapture_DisplaysResultRefreshesHistoryAndPreventsDuplicateStart()
    {
        using BenchmarkViewModel vm = Create(BackendMode.Success, out FakeBackend backend);
        await vm.RefreshGamesAsync(); vm.CountdownSeconds = 0;
        Task first = vm.StartAsync(); Task second = vm.StartAsync();
        await Task.WhenAll(first, second);
        Assert.AreEqual(1, backend.CallCount);
        Assert.AreEqual(FrameHub.App.ViewModels.Benchmark.BenchmarkUiState.Completed, vm.State);
        Assert.IsNotNull(vm.CurrentResult);
        Assert.AreEqual(1, vm.History.Count);
        Assert.IsFalse(vm.HasNoHistory);
    }

    [TestMethod]
    public async Task EmptyHistory_ReportsEmptyStateOnlyWhenListIsEmpty()
    {
        using BenchmarkViewModel vm = Create(BackendMode.Success, out _);
        await vm.RefreshHistoryAsync();
        Assert.IsTrue(vm.HasNoHistory);
        Assert.IsFalse(vm.HasHistory);
    }

    [TestMethod]
    public async Task HistoryRefresh_AutoSelectsNewestCompletedSession()
    {
        var storage = new BenchmarkStorageService(_root);
        BenchmarkSession older = SaveCompleted(storage, "game", DateTime.UtcNow.AddMinutes(-5), 100);
        BenchmarkSession newer = SaveCompleted(storage, "game", DateTime.UtcNow, 120);
        using BenchmarkViewModel vm = Create(storage, BackendMode.Success, out _);

        await vm.RefreshHistoryAsync();

        Assert.AreEqual(2, vm.History.Count);
        Assert.AreEqual(newer.Metadata.SessionId, vm.SelectedHistory?.Entry.Metadata.SessionId);
        Assert.AreNotEqual(older.Metadata.SessionId, vm.SelectedHistory?.Entry.Metadata.SessionId);
    }

    [TestMethod]
    public async Task HistoryRefresh_PreservesExistingCompletedSelection()
    {
        var storage = new BenchmarkStorageService(_root);
        BenchmarkSession older = SaveCompleted(storage, "game", DateTime.UtcNow.AddMinutes(-5), 100);
        SaveCompleted(storage, "game", DateTime.UtcNow, 120);
        using BenchmarkViewModel vm = Create(storage, BackendMode.Success, out _);
        await vm.RefreshHistoryAsync();
        vm.SelectedHistory = vm.History.Single(item => item.Entry.Metadata.SessionId == older.Metadata.SessionId);

        await vm.RefreshHistoryAsync();

        Assert.AreEqual(older.Metadata.SessionId, vm.SelectedHistory?.Entry.Metadata.SessionId);
    }

    [TestMethod]
    public async Task CompareState_IsInsufficientWithZeroCompletedSessions()
    {
        using BenchmarkViewModel vm = Create(BackendMode.Success, out _);
        await vm.RefreshHistoryAsync();
        Assert.IsTrue(vm.HasInsufficientComparisonSessions);
        Assert.IsFalse(vm.HasEnoughComparisonSessions);
    }

    [TestMethod]
    public async Task CompareState_IsInsufficientWithOneCompletedSession()
    {
        var storage = new BenchmarkStorageService(_root);
        SaveCompleted(storage, "game", DateTime.UtcNow, 100);
        using BenchmarkViewModel vm = Create(storage, BackendMode.Success, out _);
        await vm.RefreshHistoryAsync();
        Assert.IsTrue(vm.HasInsufficientComparisonSessions);
    }

    [TestMethod]
    public async Task CompareState_IsReadyWithTwoDistinctSameGameSessions()
    {
        var storage = new BenchmarkStorageService(_root);
        SaveCompleted(storage, "game", DateTime.UtcNow.AddMinutes(-5), 100);
        SaveCompleted(storage, "game", DateTime.UtcNow, 110);
        using BenchmarkViewModel vm = Create(storage, BackendMode.Success, out _);
        await vm.RefreshHistoryAsync();
        Assert.IsTrue(vm.HasEnoughComparisonSessions);
        Assert.IsFalse(vm.HasInsufficientComparisonSessions);
    }

    [TestMethod]
    public async Task HotkeyStart_UsesOnlyRunningLibraryTargetAndSkipsConfiguredCountdown()
    {
        using BenchmarkViewModel vm = Create(BackendMode.Success, out FakeBackend backend);
        await vm.RefreshGamesAsync();
        vm.CountdownSeconds = 5;
        await vm.HandleGlobalHotkeyAsync();
        Assert.AreEqual(1, backend.CallCount);
        Assert.AreEqual(5, vm.CountdownSeconds, "The stored UI countdown must not be changed by a hotkey start.");
    }

    [TestMethod]
    public async Task HotkeyStop_CancelsActiveCapture()
    {
        using BenchmarkViewModel vm = Create(BackendMode.WaitForCancellation, out _);
        await vm.RefreshGamesAsync();
        Task capture = vm.HandleGlobalHotkeyAsync();
        await Task.Delay(30);
        await vm.HandleGlobalHotkeyAsync();
        await capture;
        Assert.AreEqual(BenchmarkUiState.Cancelled, vm.State);
    }

    [TestMethod]
    public async Task HotkeyAmbiguousTargets_DoNotStartArbitraryGame()
    {
        var storage = new BenchmarkStorageService(_root);
        var backend = new FakeBackend(storage, BackendMode.Success);
        LibraryItem first = Game("a", "Alpha", @"C:\Games\alpha.exe", "alpha");
        LibraryItem second = Game("b", "Beta", @"C:\Games\beta.exe", "beta");
        var detector = new BenchmarkGameDetectionService(new FixedProcesses([
            new(101, "alpha", first.ExecutablePath, DateTime.UtcNow),
            new(202, "beta", second.ExecutablePath, DateTime.UtcNow)]));
        using var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), new FakeRuntime(), storage, detector, () => [first, second], () => backend, () => false, engineProbe: () => (true, "2.5.1", null));
        _liveVms.Add(vm);
        await vm.RefreshGamesAsync();
        await vm.HandleGlobalHotkeyAsync();
        Assert.AreEqual(0, backend.CallCount);
        Assert.IsNull(vm.SelectedGame);
    }

    [TestMethod]
    public async Task Stop_CancelsCaptureAndReturnsCancelledState()
    {
        using BenchmarkViewModel vm = Create(BackendMode.WaitForCancellation, out _);
        await vm.RefreshGamesAsync(); vm.CountdownSeconds = 0;
        Task capture = vm.StartAsync();
        await Task.Delay(20); vm.Stop(); await capture;
        Assert.AreEqual(FrameHub.App.ViewModels.Benchmark.BenchmarkUiState.Cancelled, vm.State);
    }

    [TestMethod]
    public async Task CaptureFailure_IsFriendlyAndTerminal()
    {
        using BenchmarkViewModel vm = Create(BackendMode.Failure, out _);
        await vm.RefreshGamesAsync(); vm.CountdownSeconds = 0; await vm.StartAsync();
        Assert.AreEqual(FrameHub.App.ViewModels.Benchmark.BenchmarkUiState.Failed, vm.State);
        Assert.IsFalse(string.IsNullOrWhiteSpace(vm.StatusMessage));
        StringAssert.Contains(vm.TechnicalError, "capture_failed");
    }

    [TestMethod]
    public async Task CaptureFailure_RemainsTerminalUnderRepeatedCapture()
    {
        // Regression tripwire for the stale-event race: coordinator notifications
        // drain asynchronously on the ThreadPool, so without the local-await guard
        // in OnCoordinatorStateChanged a late Capturing snapshot could overwrite the
        // Failed outcome state (baseline full-suite flake: Expected Failed, actual
        // Capturing). Repeating the scenario under suite load widens the window.
        for (int i = 0; i < 25; i++)
        {
            using BenchmarkViewModel vm = Create(BackendMode.Failure, out _);
            await vm.RefreshGamesAsync(); vm.CountdownSeconds = 0; await vm.StartAsync();
            Assert.AreEqual(BenchmarkUiState.Failed, vm.State, $"Iteration {i}: terminal failure state must survive late coordinator events.");
            Assert.IsFalse(string.IsNullOrWhiteSpace(vm.StatusMessage), $"Iteration {i}: failure must stay user-friendly.");
            StringAssert.Contains(vm.TechnicalError, "capture_failed");
        }
    }

    [TestMethod]
    public async Task LateCapturingSnapshot_AfterLocalTerminalOutcome_DoesNotOverwriteTerminalState()
    {
        // Positive control: injection delivery itself must work. A fresh VM in
        // Idle applies an injected Capturing snapshot. If this fails, the
        // delivery path (DispatchIfRequired) silently dropped the event —
        // e.g. a leftover Application.Current with a dead dispatcher from an
        // earlier test — and every assertion below would pass vacuously.
        using (BenchmarkViewModel fresh = Create(BackendMode.Success, out _))
        {
            await fresh.RefreshGamesAsync();
            Assert.AreEqual(BenchmarkUiState.Idle, fresh.State);
            InjectCoordinatorSnapshot(fresh, CoordinatorState.Capturing, isActive: false);
            Assert.AreEqual(BenchmarkUiState.Capturing, fresh.State,
                "Positive control FAILED: injected Capturing was not delivered to a fresh VM. " +
                "The event path silently dropped the snapshot (dead Application dispatcher or test ordering); " +
                "terminal assertions below would be vacuous.");
        }

        // Deterministic reproduction of the baseline full-suite flake
        // (Expected <Failed>, Actual <Capturing>): the coordinator drains state
        // snapshots asynchronously on the ThreadPool, so a stale Capturing
        // snapshot can be delivered AFTER the local outcome path already applied
        // the terminal state and the await completed (coordinator inactive, guard
        // flag cleared). Injecting that exact ordering must not move the VM out
        // of its terminal state. Covers Failed, Completed and Cancelled — the
        // same stale-active gate protects all three terminal outcomes.
        using (BenchmarkViewModel failed = Create(BackendMode.Failure, out _))
        {
            await failed.RefreshGamesAsync(); failed.CountdownSeconds = 0; await failed.StartAsync();
            Assert.AreEqual(BenchmarkUiState.Failed, failed.State);
            InjectCoordinatorSnapshot(failed, CoordinatorState.Capturing, isActive: true);
            Assert.AreEqual(BenchmarkUiState.Failed, failed.State, "Late Capturing must not overwrite local Failed.");
        }

        using (BenchmarkViewModel completed = Create(BackendMode.Success, out _))
        {
            await completed.RefreshGamesAsync(); completed.CountdownSeconds = 0; await completed.StartAsync();
            Assert.AreEqual(BenchmarkUiState.Completed, completed.State);
            InjectCoordinatorSnapshot(completed, CoordinatorState.Capturing, isActive: true);
            Assert.AreEqual(BenchmarkUiState.Completed, completed.State, "Late Capturing must not overwrite local Completed.");
        }

        using (BenchmarkViewModel cancelled = Create(BackendMode.WaitForCancellation, out _))
        {
            await cancelled.RefreshGamesAsync(); cancelled.CountdownSeconds = 0;
            Task capture = cancelled.StartAsync();
            await Task.Delay(20); cancelled.Stop(); await capture;
            Assert.AreEqual(BenchmarkUiState.Cancelled, cancelled.State);
            InjectCoordinatorSnapshot(cancelled, CoordinatorState.Capturing, isActive: true);
            Assert.AreEqual(BenchmarkUiState.Cancelled, cancelled.State, "Late Capturing must not overwrite local Cancelled.");
        }
    }

    [TestMethod]
    public async Task InOrderWaitingSnapshot_DuringLocalAwait_KeepsCountdownVisible()
    {
        // Progress must stay visible while a capture is locally awaited: the
        // stale-snapshot guard may only drop snapshots that arrived after the
        // local terminal outcome (or from an inactive coordinator), never the
        // in-order Waiting/countdown of the running capture. On the pre-fix
        // blind guard (drop every event while awaiting) the VM stays Idle here
        // and the poll below times out.
        var storage = new BenchmarkStorageService(_root);
        var backend = new ControllableFakeBackend(storage);
        var startTime = DateTime.UtcNow;
        var coordinator = new BenchmarkCaptureCoordinator(storage, () => backend, new SimpleTestIdentityProvider(startTime));
        var game = Game("g1", "Game 1", @"C:\Games\g1.exe", "g1");
        var detector = new BenchmarkGameDetectionService(new FixedProcesses([new(123, "g1", @"C:\Games\g1.exe", startTime)]));
        using var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), new FakeRuntime(), storage, detector, () => [game], () => backend, () => false, engineProbe: () => (true, "2.5.1", null), coordinator: coordinator);
        _liveVms.Add(vm);

        await vm.RefreshGamesAsync();
        vm.CountdownSeconds = 6;
        Task capture = vm.StartAsync();

        try
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (vm.State != BenchmarkUiState.Waiting && DateTime.UtcNow < deadline)
                await Task.Delay(50);
            Assert.AreEqual(BenchmarkUiState.Waiting, vm.State,
                "In-order Waiting snapshot must be applied while the capture is locally awaited (countdown/progress visible).");
            Assert.IsTrue(vm.RemainingCountdown > 0,
                $"Countdown must stay visible during local await, but RemainingCountdown was {vm.RemainingCountdown}.");

            // Wait until the real Capturing drain lands, so no coordinator event
            // is still in flight when the probe below runs: after this point the
            // only further real event is terminal (after Release).
            while (vm.State != BenchmarkUiState.Capturing && DateTime.UtcNow < deadline)
                await Task.Delay(50);
            Assert.AreEqual(BenchmarkUiState.Capturing, vm.State,
                "Real Capturing snapshot must be applied while the capture is locally awaited.");

            // In-order probe while locally awaiting: must be applied, proving
            // in-order snapshots are not suppressed (pre-fix blind guard fails here).
            InjectCoordinatorSnapshot(vm, CoordinatorState.Waiting, isActive: true);
            Assert.AreEqual(BenchmarkUiState.Waiting, vm.State,
                "In-order Waiting injected during local await must be applied, not suppressed.");
        }
        finally
        {
            backend.Release();
        }

        await capture;
        Assert.AreEqual(BenchmarkUiState.Completed, vm.State);
    }

    [DataTestMethod]
    [DataRow(CoordinatorState.Completed, BenchmarkUiState.Completed, "")]
    [DataRow(CoordinatorState.Cancelled, BenchmarkUiState.Cancelled, "")]
    [DataRow(CoordinatorState.Failed, BenchmarkUiState.Failed, "[capture_failed]")]
    public void TerminalSnapshot_OfCaptureStartedElsewhere_IsPresented(CoordinatorState coordinatorState, BenchmarkUiState expected, string technicalError)
    {
        var storage = new BenchmarkStorageService(_root);
        var runtime = new FakeRuntime();
        var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), runtime, storage, new BenchmarkGameDetectionService(new FixedProcesses([])), () => [], () => new FakeBackend(storage, BackendMode.Success), () => false, engineProbe: () => (true, "2.5.1", null), coordinator: new BenchmarkCaptureCoordinator(storage));
        _liveVms.Add(vm);

        InjectCoordinatorSnapshot(vm, coordinatorState, isActive: false);

        Assert.AreEqual(expected, vm.State);
        Assert.AreEqual(technicalError, vm.TechnicalError);
        Assert.AreNotEqual(string.Empty, vm.StatusMessage);
    }

    private static void InjectCoordinatorSnapshot(BenchmarkViewModel vm, CoordinatorState state, bool isActive)
    {
        // Invokes the private coordinator-event handler synchronously with a
        // fabricated stale snapshot. Without a live WPF dispatcher the handler
        // runs inline (directly, or via the dead-dispatcher fallback in
        // DispatchIfRequired) — the same ordering as a ThreadPool drain
        // that lands after the local outcome.
        MethodInfo? handler = typeof(BenchmarkViewModel).GetMethod(
            "OnCoordinatorStateChanged", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.IsNotNull(handler, "OnCoordinatorStateChanged handler must exist.");
        handler.Invoke(vm, [null, new BenchmarkCaptureStateSnapshot { State = state, IsActive = isActive }]);
    }

    [TestMethod]
    public void DisposingViewModel_UnsubscribesFromCoordinatorStateChanged()
    {
        var coordinator = new BenchmarkCaptureCoordinator(new BenchmarkStorageService(_root));
        var game = new LibraryItem { Id = "game", DisplayName = "Game", Source = LibrarySource.Manual, ExecutablePath = @"C:\Games\game.exe", ProcessName = "game", IsEnabled = true };
        var detector = new BenchmarkGameDetectionService(new FixedProcesses([new(123, "game", @"C:\Games\game.exe", DateTime.UtcNow)]));
        var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), new FakeRuntime(), new BenchmarkStorageService(_root), detector, () => [game], () => new FakeBackend(new BenchmarkStorageService(_root), BackendMode.Success), () => false, engineProbe: () => (true, "2.5.1", null), coordinator: coordinator);
        _liveVms.Add(vm);

        vm.Dispose();

        Assert.AreEqual(BenchmarkUiState.Idle, vm.State);
    }

    [TestMethod]
    public async Task ExternalStart_NormalCompletion_LeavesVmInactiveAndNotStuckInCompleting()
    {
        var storage = new BenchmarkStorageService(_root);
        var controllableBackend = new ControllableFakeBackend(storage);
        var coordinator = new BenchmarkCaptureCoordinator(storage, () => controllableBackend);
        var game = Game("g1", "Game 1", @"C:\Games\g1.exe", "g1");
        var startTime = DateTime.UtcNow;
        var detector = new BenchmarkGameDetectionService(new FixedProcesses([new(101, "g1", game.ExecutablePath, startTime)]));
        using var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), new FakeRuntime(), storage, detector, () => [game], () => controllableBackend, () => false, engineProbe: () => (true, "1.0", null), coordinator: coordinator);
        _liveVms.Add(vm);
        var completedNotification = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        coordinator.StateChanged += (_, snapshot) =>
        {
            if (snapshot.State == CoordinatorState.Completed) completedNotification.TrySetResult();
        };

        await vm.RefreshGamesAsync();
        Assert.IsTrue(vm.CanStart);

        var request = new BenchmarkCaptureRequest
        {
            Target = new BenchmarkTarget { LibraryItemId = game.Id, DisplayName = game.DisplayName },
            Process = new BenchmarkProcessIdentity { ProcessId = 101, ProcessName = "g1", ExecutablePath = game.ExecutablePath, StartTimeUtc = startTime },
            AppVersion = "1.0",
            DurationSeconds = 1,
            CountdownSeconds = 0
        };

        var handle = coordinator.TryStartCapture(request);
        Assert.IsTrue(handle.Accepted);
        Assert.IsTrue(handle.Start());

        await controllableBackend.WaitUntilStartedAsync();
        Assert.IsTrue(vm.IsCaptureActive, "VM should observe external capture becoming active.");

        controllableBackend.Release();
        await handle.CompletionTask!;
        await completedNotification.Task.WaitAsync(TimeSpan.FromSeconds(1));
        await vm.RefreshHistoryAsync();

        Assert.IsFalse(coordinator.IsActive);
        Assert.IsFalse(vm.IsCaptureActive, "VM must not remain active after external completion.");
        Assert.AreNotEqual(BenchmarkUiState.Completing, vm.State);
        Assert.AreEqual(BenchmarkUiState.Completed, vm.State);
        Assert.IsTrue(vm.CanStart, "Desktop Start button must be available again after external completion.");
    }

    [TestMethod]
    public async Task ExternalStart_CountdownAndStop_LeavesVmInactiveAndNotStuckInWaiting()
    {
        var storage = new BenchmarkStorageService(_root);
        var waitingSignal = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var game = Game("g1", "Game 1", @"C:\Games\g1.exe", "g1");
        var startTime = DateTime.UtcNow;
        var coordinator = new BenchmarkCaptureCoordinator(
            storage,
            () => new FakeBackend(storage, BackendMode.Success),
            identityProvider: new SimpleTestIdentityProvider(startTime),
            delayProvider: async (delay, ct) =>
            {
                waitingSignal.TrySetResult();
                await Task.Delay(1000, ct);
            });

        var detector = new BenchmarkGameDetectionService(new FixedProcesses([new(101, "g1", game.ExecutablePath, startTime)]));
        using var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), new FakeRuntime(), storage, detector, () => [game], () => new FakeBackend(storage, BackendMode.Success), () => false, engineProbe: () => (true, "1.0", null), coordinator: coordinator);
        _liveVms.Add(vm);
        var cancelledNotification = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        coordinator.StateChanged += (_, snapshot) =>
        {
            if (snapshot.State == CoordinatorState.Cancelled) cancelledNotification.TrySetResult();
        };

        await vm.RefreshGamesAsync();

        var request = new BenchmarkCaptureRequest
        {
            Target = new BenchmarkTarget { LibraryItemId = game.Id, DisplayName = game.DisplayName },
            Process = new BenchmarkProcessIdentity { ProcessId = 101, ProcessName = "g1", ExecutablePath = game.ExecutablePath, StartTimeUtc = startTime },
            AppVersion = "1.0",
            DurationSeconds = 10,
            CountdownSeconds = 5
        };

        var handle = coordinator.TryStartCapture(request);
        Assert.IsTrue(handle.Accepted);
        Assert.IsTrue(handle.Start());

        await waitingSignal.Task;
        Assert.AreEqual(BenchmarkUiState.Waiting, vm.State);

        await coordinator.StopAsync();
        await handle.CompletionTask!;
        await cancelledNotification.Task.WaitAsync(TimeSpan.FromSeconds(1));
        await vm.RefreshHistoryAsync();

        Assert.IsFalse(coordinator.IsActive);
        Assert.IsFalse(vm.IsCaptureActive, "VM must not remain in Waiting state after external cancellation.");
        Assert.AreEqual(BenchmarkUiState.Cancelled, vm.State);
    }

    [TestMethod]
    public async Task ExternalStart_Failure_LeavesVmInactiveWithFriendlyError()
    {
        var storage = new BenchmarkStorageService(_root);
        var coordinator = new BenchmarkCaptureCoordinator(storage, () => new FakeBackend(storage, BackendMode.Failure));
        var game = Game("g1", "Game 1", @"C:\Games\g1.exe", "g1");
        var startTime = DateTime.UtcNow;
        var detector = new BenchmarkGameDetectionService(new FixedProcesses([new(101, "g1", game.ExecutablePath, startTime)]));
        using var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), new FakeRuntime(), storage, detector, () => [game], () => new FakeBackend(storage, BackendMode.Failure), () => false, engineProbe: () => (true, "1.0", null), coordinator: coordinator);
        _liveVms.Add(vm);
        var failedNotification = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        coordinator.StateChanged += (_, snapshot) =>
        {
            if (snapshot.State == CoordinatorState.Failed) failedNotification.TrySetResult();
        };

        await vm.RefreshGamesAsync();

        var request = new BenchmarkCaptureRequest
        {
            Target = new BenchmarkTarget { LibraryItemId = game.Id, DisplayName = game.DisplayName },
            Process = new BenchmarkProcessIdentity { ProcessId = 101, ProcessName = "g1", ExecutablePath = game.ExecutablePath, StartTimeUtc = startTime },
            AppVersion = "1.0",
            DurationSeconds = 1,
            CountdownSeconds = 0
        };

        var handle = coordinator.TryStartCapture(request);
        Assert.IsTrue(handle.Start());
        await handle.CompletionTask!;
        await failedNotification.Task.WaitAsync(TimeSpan.FromSeconds(1));
        await vm.RefreshHistoryAsync();

        Assert.IsFalse(vm.IsCaptureActive);
        Assert.AreEqual(BenchmarkUiState.Failed, vm.State);
        Assert.IsFalse(string.IsNullOrWhiteSpace(vm.StatusMessage));
    }

    [TestMethod]
    public async Task LocalStart_DoesNotDuplicateSideEffects()
    {
        var fakeRuntime = new FakeRuntime();
        var storage = new BenchmarkStorageService(_root);
        var createdBackend = new FakeBackend(storage, BackendMode.Success);
        var game = Game("g1", "Game 1", @"C:\Games\g1.exe", "g1");
        var detector = new BenchmarkGameDetectionService(new FixedProcesses([new(101, "g1", game.ExecutablePath, DateTime.UtcNow)]));
        using var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), fakeRuntime, storage, detector, () => [game], () => createdBackend, () => false, engineProbe: () => (true, "1.0", null));
        _liveVms.Add(vm);

        await vm.RefreshGamesAsync();
        vm.CountdownSeconds = 0;

        int initialCount = fakeRuntime.Activity.Count;
        await vm.StartAsync();

        var captureActivities = fakeRuntime.Activity.Skip(initialCount).ToList();
        Assert.AreEqual(2, captureActivities.Count, "StartAsync should record exact start and completion events without duplication.");
    }

    [TestMethod]
    public async Task AfterExternalCaptureCompleted_DesktopStartIsPossible()
    {
        var storage = new BenchmarkStorageService(_root);
        var coordinator = new BenchmarkCaptureCoordinator(storage, () => new FakeBackend(storage, BackendMode.Success));
        var game = Game("g1", "Game 1", @"C:\Games\g1.exe", "g1");
        var detector = new BenchmarkGameDetectionService(new FixedProcesses([new(101, "g1", game.ExecutablePath, DateTime.UtcNow)]));
        using var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), new FakeRuntime(), storage, detector, () => [game], () => new FakeBackend(storage, BackendMode.Success), () => false, engineProbe: () => (true, "1.0", null), coordinator: coordinator);
        _liveVms.Add(vm);
        var completedNotification = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        coordinator.StateChanged += (_, snapshot) =>
        {
            if (snapshot.State == CoordinatorState.Completed) completedNotification.TrySetResult();
        };

        await vm.RefreshGamesAsync();

        var request = new BenchmarkCaptureRequest
        {
            Target = new BenchmarkTarget { LibraryItemId = game.Id, DisplayName = game.DisplayName },
            Process = new BenchmarkProcessIdentity { ProcessId = 101, ProcessName = "g1", ExecutablePath = game.ExecutablePath, StartTimeUtc = DateTime.UtcNow },
            AppVersion = "1.0",
            DurationSeconds = 1,
            CountdownSeconds = 0
        };

        var handle = coordinator.TryStartCapture(request);
        Assert.IsTrue(handle.Start());
        await handle.CompletionTask!;
        await completedNotification.Task.WaitAsync(TimeSpan.FromSeconds(1));

        Assert.IsTrue(vm.CanStart, "Start command must be available for desktop after external capture finishes.");

        vm.CountdownSeconds = 0;
        await vm.StartAsync();

        Assert.AreEqual(BenchmarkUiState.Completed, vm.State);
    }

    private BenchmarkViewModel Create(BackendMode mode, out FakeBackend backend)
    {
        var storage = new BenchmarkStorageService(_root);
        return Create(storage, mode, out backend);
    }

    private BenchmarkViewModel Create(BenchmarkStorageService storage, BackendMode mode, out FakeBackend backend)
    {
        var createdBackend = new FakeBackend(storage, mode);
        backend = createdBackend;
        var game = new LibraryItem { Id = "game", DisplayName = "Game", Source = LibrarySource.Manual, ExecutablePath = @"C:\Games\game.exe", ProcessName = "game", IsEnabled = true };
        var detector = new BenchmarkGameDetectionService(new FixedProcesses([new(123, "game", @"C:\Games\game.exe", DateTime.UtcNow)]));
        var vm = new BenchmarkViewModel(new LocalizationService(new SettingsService()), new FakeRuntime(), storage, detector, () => [game], () => createdBackend, () => false, engineProbe: () => (true, "2.5.1", null));
        _liveVms.Add(vm);
        return vm;
    }

    private static BenchmarkSession SaveCompleted(BenchmarkStorageService storage, string gameId, DateTime startUtc, double averageFps)
    {
        BenchmarkSession session = storage.CreateSession(
            new BenchmarkTarget { LibraryItemId = gameId, DisplayName = "Game", LibrarySource = "Manual" },
            new BenchmarkProcessIdentity { ProcessId = 123, ProcessName = "game", StartTimeUtc = startUtc },
            "0.6.0",
            startUtc);
        session.Metadata.Status = BenchmarkSessionStatus.Completed;
        session.Metadata.CaptureDurationSeconds = 30;
        session.Metadata.AnalyzedDurationSeconds = 30;
        storage.SaveSession(session);
        storage.SaveSummary(session, new BenchmarkSummary
        {
            SessionId = session.Metadata.SessionId,
            CaptureDurationSeconds = 30,
            AnalyzedDurationSeconds = 30,
            SelectedSwapChainAddress = "0x1",
            PrimaryPresentedMetrics = new BenchmarkMetricSet { ValidFrameCount = 1, AverageFps = averageFps, OnePercentLowFps = averageFps * .8, PointOnePercentLowFps = averageFps * .7, P99FrameTimeMs = 10 },
            Quality = new BenchmarkQualityResult { Level = BenchmarkQualityLevel.Valid }
        });
        File.WriteAllText(session.RawDataPath, JsonSerializer.Serialize(new[] { new BenchmarkFrameSample { ProcessId = 123, SwapChainAddress = "0x1", MsBetweenPresents = 10 } }));
        return session;
    }

    private static LibraryItem Game(string id, string name, string path, string processName) => new() { Id = id, DisplayName = name, Source = LibrarySource.Manual, ExecutablePath = path, ProcessName = processName, Type = LibraryItemType.Game, IsEnabled = true };

    private sealed class SimpleTestIdentityProvider(DateTime startTime, string processName = "g1", string executablePath = @"C:\Games\g1.exe") : IBenchmarkProcessIdentityProvider
    {
        public BenchmarkProcessIdentity GetCurrentIdentity(int processId, BenchmarkTarget target)
            => new() { ProcessId = processId, ProcessName = processName, ExecutablePath = executablePath, StartTimeUtc = startTime };
    }

    private enum BackendMode { Success, WaitForCancellation, Failure }
    private sealed class ControllableFakeBackend(BenchmarkStorageService storage) : IBenchmarkCaptureBackend
    {
        private readonly TaskCompletionSource _startedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _releaseTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task WaitUntilStartedAsync() => _startedTcs.Task;
        public void Release() => _releaseTcs.TrySetResult();

        public async Task<BenchmarkCaptureResult> CaptureAsync(BenchmarkSession session, CancellationToken cancellationToken = default)
        {
            _startedTcs.TrySetResult();
            await _releaseTcs.Task;

            session.Metadata.Status = BenchmarkSessionStatus.Completed; session.Metadata.CaptureDurationSeconds = 1; session.Metadata.AnalyzedDurationSeconds = 0.016;
            var summary = new BenchmarkSummary { SessionId = session.Metadata.SessionId, CaptureDurationSeconds = 1, AnalyzedDurationSeconds = 0.016, SelectedSwapChainAddress = "0x1", PrimaryPresentedMetrics = new BenchmarkMetricSet { ValidFrameCount = 1, AverageFps = 62.5, OnePercentLowFps = 62.5, PointOnePercentLowFps = 62.5, P99FrameTimeMs = 16 }, Quality = new BenchmarkQualityResult { Level = BenchmarkQualityLevel.Valid } };
            storage.SaveSession(session); storage.SaveSummary(session, summary);
            File.WriteAllText(session.RawDataPath, JsonSerializer.Serialize(new[] { new BenchmarkFrameSample { ProcessId = 123, SwapChainAddress = "0x1", MsBetweenPresents = 16 } }));
            return new BenchmarkCaptureResult { Session = session, Summary = summary };
        }
    }
    private sealed class FakeBackend(BenchmarkStorageService storage, BackendMode mode) : IBenchmarkCaptureBackend
    {
        public int CallCount { get; private set; }
        public async Task<BenchmarkCaptureResult> CaptureAsync(BenchmarkSession session, CancellationToken cancellationToken = default)
        {
            CallCount++;
            if (mode == BackendMode.WaitForCancellation) { await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken); }
            if (mode == BackendMode.Failure) throw new BenchmarkException("capture_failed", "Synthetic failure");
            session.Metadata.Status = BenchmarkSessionStatus.Completed; session.Metadata.CaptureDurationSeconds = 1; session.Metadata.AnalyzedDurationSeconds = 0.016;
            var summary = new BenchmarkSummary { SessionId = session.Metadata.SessionId, CaptureDurationSeconds = 1, AnalyzedDurationSeconds = 0.016, SelectedSwapChainAddress = "0x1", PrimaryPresentedMetrics = new BenchmarkMetricSet { ValidFrameCount = 1, AverageFps = 62.5, OnePercentLowFps = 62.5, PointOnePercentLowFps = 62.5, P99FrameTimeMs = 16 }, Quality = new BenchmarkQualityResult { Level = BenchmarkQualityLevel.Valid } };
            storage.SaveSession(session); storage.SaveSummary(session, summary);
            File.WriteAllText(session.RawDataPath, JsonSerializer.Serialize(new[] { new BenchmarkFrameSample { ProcessId = 123, SwapChainAddress = "0x1", MsBetweenPresents = 16 } }));
            return new BenchmarkCaptureResult { Session = session, Summary = summary };
        }
    }
    private sealed class FixedProcesses(IReadOnlyList<BenchmarkProcessSnapshot> items) : IBenchmarkProcessSnapshotProvider { public IReadOnlyList<BenchmarkProcessSnapshot> GetProcesses() => items; }
    private sealed class FakeRuntime : IBenchmarkRuntimeContext
    {
        public AppSettings Settings { get; } = new();
        public List<ProcessProfile> Profiles { get; } = [];
        public string? LastAppliedProfile => null;
        public IBenchmarkCaptureCoordinator BenchmarkCoordinator { get; } = new BenchmarkCaptureCoordinator();
        public List<string> Activity { get; } = [];
        public void AddActivity(string message, string level = "Info") => Activity.Add(message);
    }
}
