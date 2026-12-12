using System.Diagnostics;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services;
using FrameHub.Core.Services.SessionOptimization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class OptimizationRetryTests
{
    [DataTestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void IncompleteApplication_IsRetriedUntilAllRequestedOperationsSucceed(bool coreSucceeds, bool prioritySucceeds)
    {
        using Process process = Process.GetCurrentProcess();
        var native = new RecordingProcessService { CoreSucceeds = coreSucceeds, PrioritySucceeds = prioritySucceeds };
        var optimization = new OptimizationService(native, () => new Dictionary<int, uint>());
        ProcessProfile profile = Profile(process);
        ProcessGroupSnapshot snapshot = Snapshot(process);

        OptimizationResult first = Apply(optimization, profile, snapshot);
        Assert.AreEqual(coreSucceeds || prioritySucceeds, first.Success,
            "The outcome must continue to report any completed operation as partial success.");
        Assert.AreEqual(coreSucceeds, first.CoreApplied);
        Assert.AreEqual(prioritySucceeds, first.PriorityApplied);

        native.CoreSucceeds = true;
        native.PrioritySucceeds = true;
        OptimizationResult retry = Apply(optimization, profile, snapshot);

        Assert.IsTrue(retry.CoreApplied, "Incomplete profiles must retry the core operation rather than hit the full-profile cache.");
        Assert.IsTrue(retry.PriorityApplied, "Incomplete profiles must retry the priority operation rather than hit the full-profile cache.");
        Assert.AreEqual(2, native.CoreCalls);
        Assert.AreEqual(2, native.PriorityCalls);
        Assert.AreEqual("SKIPPED_ALREADY_APPLIED", Apply(optimization, profile, snapshot).Message);
        Assert.AreEqual(2, native.CoreCalls, "Fully applied profiles must still be deduplicated.");
        Assert.AreEqual(2, native.PriorityCalls);
    }

    [DataTestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(false, false)]
    public void FailedForcedApplication_InvalidatesPreviousCompleteSignature(bool coreSucceeds, bool prioritySucceeds)
    {
        using Process process = Process.GetCurrentProcess();
        var native = new RecordingProcessService();
        var optimization = new OptimizationService(native, () => new Dictionary<int, uint>());
        ProcessProfile profile = Profile(process);
        ProcessGroupSnapshot snapshot = Snapshot(process);
        Assert.IsTrue(Apply(optimization, profile, snapshot).Success);

        native.CoreSucceeds = coreSucceeds;
        native.PrioritySucceeds = prioritySucceeds;
        OptimizationResult forced = Apply(optimization, profile, snapshot, force: true);
        Assert.AreEqual(coreSucceeds, forced.CoreApplied);
        Assert.AreEqual(prioritySucceeds, forced.PriorityApplied);

        native.CoreSucceeds = true;
        native.PrioritySucceeds = true;
        OptimizationResult retry = Apply(optimization, profile, snapshot);
        Assert.IsTrue(retry.CoreApplied, "An incomplete forced attempt must invalidate the earlier complete cache entry.");
        Assert.IsTrue(retry.PriorityApplied);
        Assert.AreEqual(3, native.CoreCalls);
        Assert.AreEqual(3, native.PriorityCalls);
    }

    [DataTestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void CompleteSingleOperation_IsCachedWithoutRequiringDisabledOperation(bool applyCore, bool applyPriority)
    {
        using Process process = Process.GetCurrentProcess();
        var native = new RecordingProcessService();
        var optimization = new OptimizationService(native, () => new Dictionary<int, uint>());
        ProcessProfile profile = Profile(process);
        profile.ApplyCoreOptimization = applyCore;
        profile.ApplyPriority = applyPriority;
        ProcessGroupSnapshot snapshot = Snapshot(process);

        Assert.IsTrue(Apply(optimization, profile, snapshot).Success);
        Assert.AreEqual("SKIPPED_ALREADY_APPLIED", Apply(optimization, profile, snapshot).Message);
        Assert.AreEqual(applyCore ? 1 : 0, native.CoreCalls);
        Assert.AreEqual(applyPriority ? 1 : 0, native.PriorityCalls);
    }

    [TestMethod]
    public void ProfileWrites_HappenWhileTheProcessIsPinned()
    {
        using Process process = Process.GetCurrentProcess();
        var native = new RecordingProcessService();
        var optimization = new OptimizationService(native, () => new Dictionary<int, uint>());

        Assert.IsTrue(Apply(optimization, Profile(process), Snapshot(process)).Success);

        Assert.AreEqual(2, native.WritesWhilePinned);
        Assert.AreEqual(0, native.OpenPins, "The pin must be released after the writes.");
    }

    [TestMethod]
    public void ProfileWrites_AreSkippedWhenTheProcessCannotBePinned()
    {
        using Process process = Process.GetCurrentProcess();
        var native = new RecordingProcessService { PinSucceeds = false };
        var optimization = new OptimizationService(native, () => new Dictionary<int, uint>());

        OptimizationBatchResult batch = optimization.ApplyProfilesForSnapshots(
            [Profile(process)], [Snapshot(process)], allowRealtimePriority: false, force: true);

        Assert.AreEqual(0, batch.Total);
        Assert.AreEqual(0, native.CoreCalls + native.PriorityCalls);
    }

    [TestMethod]
    public void SessionCpuSelection_IsWrittenWhileTheExpectedInstanceIsPinned()
    {
        var native = new RecordingProcessService();

        string applied = ApplySessionSelection(native);

        Assert.AreEqual("OK_AFFINITY", applied);
        Assert.AreEqual(1, native.WritesWhilePinned);
        Assert.AreEqual(0, native.OpenPins, "The pin is released after the write.");
    }

    [TestMethod]
    public void SessionCpuSelection_IsRefusedWhenTheInstanceCannotBePinned()
    {
        var native = new RecordingProcessService { PinSucceeds = false };

        string applied = ApplySessionSelection(native);

        Assert.AreEqual("ERR_TARGET_CHANGED", applied);
        Assert.AreEqual(0, native.CoreCalls);
    }

    private static string ApplySessionSelection(ProcessService native)
    {
        var backend = new SessionCpuControlBackend(() => [], () => new Dictionary<int, uint>(), native);
        var identity = new BenchmarkProcessIdentity { ProcessId = 4321, ProcessName = "game", StartTimeUtc = DateTime.UtcNow };
        return backend.ApplySelection(identity, new SessionCpuSelection(OptimizationMode.Affinity, 1));
    }

    [TestMethod]
    public void PinProcess_AcceptsOnlyTheSameProcessInstance()
    {
        using Process process = Process.GetCurrentProcess();
        var service = new ProcessService();
        DateTime started = process.StartTime.ToUniversalTime();

        using IDisposable? pin = service.PinProcess(new ProcessInstanceKey(process.Id, started));

        Assert.IsNotNull(pin);
        Assert.IsNull(service.PinProcess(new ProcessInstanceKey(process.Id, started.AddSeconds(-1))));
        Assert.IsNull(service.PinProcess(new ProcessInstanceKey(process.Id, default)));
    }

    private static ProcessProfile Profile(Process process) => new()
    {
        ProcessName = process.ProcessName,
        IsEnabled = true,
        ApplyCoreOptimization = true,
        ApplyPriority = true,
        AffinityMask = 1,
        OptimizationMode = OptimizationMode.Affinity,
        Priority = "Normal"
    };

    private static ProcessGroupSnapshot Snapshot(Process process) => new()
    {
        Name = process.ProcessName,
        Instances = [new ProcessInstanceKey(process.Id, process.StartTime.ToUniversalTime())]
    };

    private static OptimizationResult Apply(OptimizationService service, ProcessProfile profile, ProcessGroupSnapshot snapshot, bool force = false) =>
        service.ApplyProfilesForSnapshots([profile], [snapshot], allowRealtimePriority: false, force).Results.Single();

    private sealed class RecordingProcessService : ProcessService
    {
        public bool CoreSucceeds { get; set; } = true;
        public bool PrioritySucceeds { get; set; } = true;
        public int CoreCalls { get; private set; }
        public int PriorityCalls { get; private set; }

        public bool PinSucceeds { get; set; } = true;
        public int OpenPins { get; private set; }
        public int WritesWhilePinned { get; private set; }

        public override IDisposable? PinProcess(ProcessInstanceKey key) => PinSucceeds ? new Pin(this) : null;

        public override string ApplyCoreOptimization(int pid, long mask, OptimizationMode mode, Dictionary<int, uint> cpuSetMap)
        {
            if (OpenPins > 0) WritesWhilePinned++;
            CoreCalls++;
            return CoreSucceeds ? "OK_AFFINITY" : "ERR_SYNTHETIC";
        }

        private ProcessPriorityClass? _priority;

        public override bool SetPriority(int pid, ProcessPriorityClass priority)
        {
            if (OpenPins > 0) WritesWhilePinned++;
            PriorityCalls++;
            if (PrioritySucceeds) _priority = priority;
            return PrioritySucceeds;
        }

        // Synthetic priority: the real test-host priority differs between machines (CI runners),
        // which the profile drift check would otherwise read as "changed since applied".
        public override ProcessPriorityClass? GetPriority(int pid) => _priority;

        private sealed class Pin : IDisposable
        {
            private readonly RecordingProcessService _owner;

            public Pin(RecordingProcessService owner)
            {
                _owner = owner;
                _owner.OpenPins++;
            }

            public void Dispose() => _owner.OpenPins--;
        }
    }
}
