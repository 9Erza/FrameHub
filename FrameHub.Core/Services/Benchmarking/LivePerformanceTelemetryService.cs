using FrameHub.Core.Logging;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services.Library;

namespace FrameHub.Core.Services.Benchmarking;

public interface ILivePerformanceTelemetryService : IDisposable
{
    LivePerformanceSnapshot? CurrentSnapshot { get; }
    void Start();
    Task StopAsync();
}

public sealed class LivePerformanceTelemetryService : ILivePerformanceTelemetryService, ILivePresentMonPreemption
{
    private const uint FrameCapacity = 256;
    private static readonly PmMetric[] RequestedMetrics = [PmMetric.SwapChainAddress, PmMetric.BetweenPresents];
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(5);

    private readonly IActiveGameMonitor _activeGameMonitor;
    private readonly IBenchmarkCaptureCoordinator _benchmarkCoordinator;
    private readonly Func<IPresentMonApi> _apiFactory;
    private readonly ILogger _logger;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayProvider;
    private readonly object _lock = new();
    private readonly object _preemptionLock = new();

    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private bool _disposed;
    private volatile LivePerformanceSnapshot? _currentSnapshot;

    private volatile bool _preempted;
    private bool _ownsNativeSession;
    private bool _preemptionReleaseRequested;
    private NativeOwnershipState _nativeOwnershipState = NativeOwnershipState.Released;
    private long _nativeGeneration;
    private long _activeNativeGeneration;
    private TaskCompletionSource<bool>? _nativeSessionReleased;

    public LivePerformanceSnapshot? CurrentSnapshot => _currentSnapshot;

    public LivePerformanceTelemetryService(
        IActiveGameMonitor activeGameMonitor,
        IBenchmarkCaptureCoordinator benchmarkCoordinator,
        Func<IPresentMonApi>? apiFactory = null,
        ILogger? logger = null,
        Func<TimeSpan, CancellationToken, Task>? delayProvider = null)
    {
        _activeGameMonitor = activeGameMonitor ?? throw new ArgumentNullException(nameof(activeGameMonitor));
        _benchmarkCoordinator = benchmarkCoordinator ?? throw new ArgumentNullException(nameof(benchmarkCoordinator));
        _apiFactory = apiFactory ?? (() => new PresentMonApi());
        _logger = logger ?? LoggerService.Instance;
        _delayProvider = delayProvider ?? Task.Delay;

        _benchmarkCoordinator.StateChanged += OnBenchmarkStateChanged;
    }

    private void OnBenchmarkStateChanged(object? sender, BenchmarkCaptureStateSnapshot e)
    {
        if (e.IsActive)
        {
            lock (_preemptionLock)
            {
                _preemptionReleaseRequested = false;
                _preempted = true;
            }
            _currentSnapshot = null;
        }
        else
        {
            ReleasePresentMonPreemption();
        }
    }

    public async Task<bool> RequestPresentMonReleaseAsync(CancellationToken cancellationToken)
    {
        _currentSnapshot = null;

        Task<bool>? releaseTask;
        bool releaseConfirmed;
        lock (_preemptionLock)
        {
            _preemptionReleaseRequested = false;
            _preempted = true;
            releaseTask = _ownsNativeSession ? _nativeSessionReleased?.Task : null;
            releaseConfirmed = _nativeOwnershipState == NativeOwnershipState.Released;
        }

        return releaseTask != null
            ? await releaseTask.WaitAsync(cancellationToken).ConfigureAwait(false)
            : releaseConfirmed;
    }

    public void ReleasePresentMonPreemption()
    {
        lock (_preemptionLock)
        {
            if (_ownsNativeSession)
            {
                _preemptionReleaseRequested = true;
                return;
            }

            if (_nativeOwnershipState == NativeOwnershipState.ReleaseFailedRecoverable)
            {
                _nativeOwnershipState = NativeOwnershipState.RecoveryPending;
            }
            _preemptionReleaseRequested = false;
            _preempted = false;
        }
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_disposed) return;
            if (_loopTask != null && !_loopTask.IsCompleted) return;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loopTask = Task.Run(() => RunTelemetryLoopAsync(token), token);
        }
    }

    /// <summary>Test hook: true while the telemetry loop task is running.</summary>
    public bool IsLoopRunningForTesting
    {
        get
        {
            lock (_lock)
            {
                return _loopTask != null && !_loopTask.IsCompleted;
            }
        }
    }

    public async Task StopAsync()
    {
        Task? taskToWait = null;
        CancellationTokenSource? ctsToDispose = null;

        lock (_lock)
        {
            if (_loopTask == null) return;

            ctsToDispose = _cts;
            taskToWait = _loopTask;
            _cts = null;
            _loopTask = null;
        }

        if (ctsToDispose != null)
        {
            try { ctsToDispose.Cancel(); } catch { }
        }

        if (taskToWait != null)
        {
            try
            {
                await taskToWait.WaitAsync(TimeSpan.FromMilliseconds(1000)).ConfigureAwait(false);
            }
            catch { }
        }

        if (ctsToDispose != null)
        {
            try { ctsToDispose.Dispose(); } catch { }
        }
    }

    private async Task RunTelemetryLoopAsync(CancellationToken cancellationToken)
    {
        var tracking = new TrackingState();
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                TimeSpan delay = PollOnce(tracking);
                if (delay > TimeSpan.Zero)
                {
                    await WaitDelayAsync(delay, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _currentSnapshot = null;
            TeardownOwnedSession(tracking);
        }
    }

    /// <summary>A benchmark owns PresentMon; live telemetry must not open or keep a session.</summary>
    private bool IsBlockedByBenchmark => _benchmarkCoordinator.IsActive || _preempted;

    /// <summary>One poll. Returns how long to wait before the next one; zero polls again at once.</summary>
    private TimeSpan PollOnce(TrackingState tracking)
    {
        if (IsBlockedByBenchmark)
        {
            _preempted = true;
            Detach(tracking);
            return PollInterval;
        }

        _preempted = false;

        // Eligibility gate before any PresentMon session creation: active-game visibility
        // alone never authorizes PresentMon. Benchmark-ineligible games (AllowBenchmark == false)
        // and any protected Riot identity tear down an existing session and stay idle.
        ActiveGameSnapshot? activeGame = _activeGameMonitor.CurrentSnapshot;
        if (activeGame is not { Process.ProcessId: > 0 } || !IsLiveTelemetryEligible(activeGame))
        {
            Detach(tracking);
            return PollInterval;
        }

        if (!tracking.IsTracking(activeGame))
        {
            Detach(tracking);
        }

        if (tracking.Session == 0 && TryAttach(tracking, activeGame) is { } retryAfter)
        {
            return retryAfter;
        }

        return PublishNewFrames(tracking);
    }

    private void Detach(TrackingState tracking)
    {
        _currentSnapshot = null;
        tracking.Window.Clear();
        TeardownOwnedSession(tracking);
    }

    /// <summary>Null when a session now tracks the game; otherwise how long to wait.</summary>
    private TimeSpan? TryAttach(TrackingState tracking, ActiveGameSnapshot activeGame)
    {
        if (IsBlockedByBenchmark) return TimeSpan.Zero;
        if (!TryAcquireNativeSessionOwnership()) return PollInterval;

        try
        {
            OpenFrameQuery(tracking);
            if (IsBlockedByBenchmark)
            {
                TeardownOwnedSession(tracking);
                return TimeSpan.Zero;
            }

            StartTracking(tracking, activeGame);
            return null;
        }
        catch (Exception ex)
        {
            _logger.Warn($"LivePerformanceTelemetryService PresentMon session init failed: {ex.Message}");
            Detach(tracking);
            return RetryInterval;
        }
    }

    private void OpenFrameQuery(TrackingState tracking)
    {
        IPresentMonApi api = tracking.Api = _apiFactory();
        PmStatus openStatus = api.OpenSession(out tracking.Session);
        if (openStatus != PmStatus.Success)
        {
            throw new BenchmarkException("presentmon_api_status", $"OpenSession returned {openStatus}");
        }

        IReadOnlyDictionary<PmMetric, PmFrameMetricInfo> metrics = tracking.Metrics = api.GetFrameMetricInfo(tracking.Session);
        PmMetric[] validMetrics = RequestedMetrics.Where(metric => IsFrameMetric(metrics, metric)).ToArray();
        if (validMetrics.Length != RequestedMetrics.Length)
        {
            throw new BenchmarkException("presentmon_api_metric_unavailable", "PresentMon API missing required metrics for live telemetry.");
        }

        tracking.Elements = validMetrics.Select(m => new PmQueryElement { Metric = m, Stat = PmStat.None }).ToArray();
        PmStatus regStatus = api.RegisterFrameQuery(tracking.Session, tracking.Elements, out tracking.Query, out tracking.BlobSize);
        if (regStatus != PmStatus.Success || tracking.BlobSize == 0)
        {
            throw new BenchmarkException("presentmon_api_invalid_blob", $"RegisterFrameQuery failed with {regStatus}, blobSize={tracking.BlobSize}");
        }

        tracking.Blobs = new byte[checked((int)(tracking.BlobSize * FrameCapacity))];
    }

    private static bool IsFrameMetric(IReadOnlyDictionary<PmMetric, PmFrameMetricInfo> metrics, PmMetric metric) =>
        metrics.TryGetValue(metric, out var info)
        && info.MetricType is PmMetricType.FrameEvent or PmMetricType.DynamicFrame
        && info.FrameType != PmDataType.Void;

    private static void StartTracking(TrackingState tracking, ActiveGameSnapshot activeGame)
    {
        uint processId = (uint)activeGame.Process.ProcessId;
        PmStatus trackStatus = tracking.Api!.StartTrackingProcess(tracking.Session, processId);
        if (trackStatus != PmStatus.Success)
        {
            throw new BenchmarkException("presentmon_api_status", $"StartTrackingProcess failed with {trackStatus}");
        }

        tracking.ProcessId = processId;
        tracking.LibraryItemId = activeGame.LibraryItem.Id;
        tracking.ProcessStartTimeUtc = activeGame.Process.StartTimeUtc;
    }

    private TimeSpan PublishNewFrames(TrackingState tracking)
    {
        if (IsBlockedByBenchmark)
        {
            Detach(tracking);
            return TimeSpan.Zero;
        }

        DateTime now = DateTime.UtcNow;
        uint count = FrameCapacity;
        PmStatus consumeStatus;
        try
        {
            consumeStatus = tracking.Api!.ConsumeFrames(tracking.Query, tracking.ProcessId, tracking.Blobs, ref count);
        }
        catch (Exception ex)
        {
            _logger.Warn($"ConsumeFrames threw exception: {ex.Message}");
            consumeStatus = PmStatus.Failure;
        }

        if (consumeStatus != PmStatus.Success)
        {
            _logger.Warn($"Live telemetry consume error: {consumeStatus}");
            Detach(tracking);
            return RetryInterval;
        }

        BufferFrames(tracking, count, now);
        tracking.Window.Prune(now);

        if (IsBlockedByBenchmark)
        {
            Detach(tracking);
        }
        else
        {
            _currentSnapshot = tracking.Window.Summarize((int)tracking.ProcessId, tracking.LibraryItemId, now);
        }

        return PollInterval;
    }

    private static void BufferFrames(TrackingState tracking, uint count, DateTime receivedAt)
    {
        for (uint i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> blob = tracking.Blobs.AsSpan(checked((int)(i * tracking.BlobSize)), checked((int)tracking.BlobSize));
            string swapChain = TryFindMetric(tracking.Elements, PmMetric.SwapChainAddress, out PmQueryElement swap)
                ? $"0x{ReadU64(blob, swap):X}"
                : "0x0";
            double? betweenPresents = ReadMetricNumber(blob, tracking.Elements, tracking.Metrics, PmMetric.BetweenPresents);
            if (betweenPresents is > 0 and var frametime && double.IsFinite(frametime))
            {
                tracking.Window.Add(swapChain, frametime, receivedAt);
            }
        }
    }

    private async Task WaitDelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        try
        {
            await _delayProvider(delay, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
    }

    private bool TryAcquireNativeSessionOwnership()
    {
        lock (_preemptionLock)
        {
            if (_preempted || _ownsNativeSession || _nativeOwnershipState is not (NativeOwnershipState.Released or NativeOwnershipState.RecoveryPending))
            {
                return false;
            }

            _ownsNativeSession = true;
            _nativeOwnershipState = NativeOwnershipState.Owned;
            _activeNativeGeneration = ++_nativeGeneration;
            _nativeSessionReleased = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            return true;
        }
    }

    /// <summary>
    /// Live PresentMon eligibility. Delegated to the shared RiotGameProcesses.IsPassivePerformanceEligible authority.
    /// </summary>
    private static bool IsLiveTelemetryEligible(ActiveGameSnapshot activeGame)
    {
        return RiotGameProcesses.IsPassivePerformanceEligible(activeGame.LibraryItem, activeGame.Process.ProcessName);
    }

    private void TeardownOwnedSession(TrackingState tracking)
    {
        long generation;
        lock (_preemptionLock)
        {
            generation = _activeNativeGeneration;
        }

        NativeTeardownResult teardown = TeardownSession(ref tracking.Api, ref tracking.Session, ref tracking.Query, ref tracking.ProcessId);
        lock (_preemptionLock)
        {
            if (!_ownsNativeSession || generation != _activeNativeGeneration)
            {
                return;
            }

            _ownsNativeSession = false;
            _nativeOwnershipState = teardown.ReleaseConfirmed
                ? NativeOwnershipState.Released
                : teardown.FreshOwnershipSafe
                    ? NativeOwnershipState.ReleaseFailedRecoverable
                    : NativeOwnershipState.ReleaseFailedUncertain;
            _nativeSessionReleased?.TrySetResult(teardown.ReleaseConfirmed);
            _nativeSessionReleased = null;
            if (_preemptionReleaseRequested)
            {
                if (_nativeOwnershipState == NativeOwnershipState.ReleaseFailedRecoverable)
                {
                    _nativeOwnershipState = NativeOwnershipState.RecoveryPending;
                }
                _preemptionReleaseRequested = false;
                _preempted = false;
            }
        }
    }

    private static NativeTeardownResult TeardownSession(ref IPresentMonApi? api, ref nint session, ref nint query, ref uint trackingPid)
    {
        bool succeeded = true;
        bool disposeSucceeded = true;
        bool closeConfirmed = session == 0;
        if (api != null)
        {
            if (trackingPid != 0 && session != 0)
            {
                try { succeeded &= api.StopTrackingProcess(session, trackingPid) == PmStatus.Success; } catch { succeeded = false; }
                trackingPid = 0;
            }
            if (query != 0)
            {
                try { succeeded &= api.FreeFrameQuery(query) == PmStatus.Success; } catch { succeeded = false; }
                query = 0;
            }
            if (session != 0)
            {
                try
                {
                    closeConfirmed = api.CloseSession(session) == PmStatus.Success;
                    succeeded &= closeConfirmed;
                }
                catch
                {
                    succeeded = false;
                    closeConfirmed = false;
                }
                session = 0;
            }
            try { api.Dispose(); }
            catch
            {
                succeeded = false;
                disposeSucceeded = false;
            }
            api = null;
        }
        // Unloading the API DLL does not close or prove closure of a native PresentMon session.
        // Fresh ownership is safe only when the native close was confirmed and wrapper disposal succeeded.
        return new NativeTeardownResult(succeeded, closeConfirmed && disposeSucceeded);
    }

    /// <summary>Everything the loop holds for the game it currently tracks. Owned by the loop only.</summary>
    private sealed class TrackingState
    {
        public IPresentMonApi? Api;
        public nint Session;
        public nint Query;
        public uint ProcessId;
        public uint BlobSize;
        public byte[] Blobs = [];
        public PmQueryElement[] Elements = [];
        public IReadOnlyDictionary<PmMetric, PmFrameMetricInfo> Metrics = new Dictionary<PmMetric, PmFrameMetricInfo>();
        public string? LibraryItemId;
        public DateTime ProcessStartTimeUtc;
        public LiveFrameWindow Window { get; } = new();

        public bool IsTracking(ActiveGameSnapshot game) =>
            ProcessId == (uint)game.Process.ProcessId
            && ProcessStartTimeUtc == game.Process.StartTimeUtc
            && string.Equals(LibraryItemId, game.LibraryItem.Id, StringComparison.OrdinalIgnoreCase);
    }

    private enum NativeOwnershipState
    {
        Released,
        Owned,
        ReleaseFailedRecoverable,
        RecoveryPending,
        ReleaseFailedUncertain
    }

    private readonly record struct NativeTeardownResult(bool ReleaseConfirmed, bool FreshOwnershipSafe);

    private static bool TryFindMetric(PmQueryElement[] elements, PmMetric metric, out PmQueryElement result)
    {
        foreach (var element in elements)
        {
            if (element.Metric == metric)
            {
                result = element;
                return true;
            }
        }
        result = default;
        return false;
    }

    private static double? ReadMetricNumber(ReadOnlySpan<byte> blob, PmQueryElement[] elements, IReadOnlyDictionary<PmMetric, PmFrameMetricInfo> types, PmMetric metric) =>
        TryFindMetric(elements, metric, out var el) && types.TryGetValue(metric, out var info) ? ReadNumber(blob, el, info.FrameType) : null;

    private static ReadOnlySpan<byte> Slice(ReadOnlySpan<byte> blob, PmQueryElement element) => blob.Slice(checked((int)element.DataOffset), checked((int)element.DataSize));
    private static ulong ReadU64(ReadOnlySpan<byte> blob, PmQueryElement element) => Slice(blob, element).Length >= 8 ? System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(Slice(blob, element)) : 0;
    private static double? ReadNumber(ReadOnlySpan<byte> blob, PmQueryElement element, PmDataType type)
    {
        ReadOnlySpan<byte> value = Slice(blob, element);
        double? result = type switch
        {
            PmDataType.Double when value.Length >= 8 => BitConverter.Int64BitsToDouble((long)System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(value)),
            PmDataType.Int32 when value.Length >= 4 => System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(value),
            PmDataType.UInt32 or PmDataType.Enum when value.Length >= 4 => System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(value),
            PmDataType.UInt64 when value.Length >= 8 => System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(value),
            PmDataType.Bool when value.Length >= 1 => value[0] == 0 ? 0 : 1,
            _ => null
        };
        return result is double number && double.IsNaN(number) ? null : result;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
        }

        _benchmarkCoordinator.StateChanged -= OnBenchmarkStateChanged;
        StopAsync().GetAwaiter().GetResult();
    }
}
