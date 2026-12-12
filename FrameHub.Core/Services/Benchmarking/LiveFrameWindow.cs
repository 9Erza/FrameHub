using FrameHub.Core.Models.Benchmarking;

namespace FrameHub.Core.Services.Benchmarking;

/// <summary>Rolling three-second frametime window per swap chain for the live overlay values.</summary>
internal sealed class LiveFrameWindow
{
    private readonly Dictionary<string, List<(double FrametimeMs, DateTime ReceivedAt)>> _swapChains =
        new(StringComparer.OrdinalIgnoreCase);

    public void Add(string swapChain, double frametimeMs, DateTime receivedAt)
    {
        if (!_swapChains.TryGetValue(swapChain, out var samples))
        {
            _swapChains[swapChain] = samples = [];
        }

        samples.Add((frametimeMs, receivedAt));
    }

    public void Clear() => _swapChains.Clear();

    public void Prune(DateTime now)
    {
        foreach (var (swapChain, samples) in _swapChains.ToArray())
        {
            samples.RemoveAll(sample => (now - sample.ReceivedAt).TotalSeconds > 3.0);
            if (samples.Count == 0) _swapChains.Remove(swapChain);
        }
    }

    /// <summary>
    /// Values of the busiest swap chain: current FPS from the last second (or the whole window when
    /// that is empty), lows from the whole window. Null without samples.
    /// </summary>
    public LivePerformanceSnapshot? Summarize(int processId, string? libraryItemId, DateTime now)
    {
        var busiest = _swapChains
            .OrderByDescending(x => x.Value.Count)
            .ThenByDescending(x => x.Value.Sum(s => s.FrametimeMs))
            .ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        if (busiest.Value is not { Count: > 0 } samples) return null;

        List<double> window = samples.Select(s => s.FrametimeMs).ToList();
        List<double> lastSecond = samples
            .Where(s => (now - s.ReceivedAt).TotalSeconds <= 1.0)
            .Select(s => s.FrametimeMs)
            .ToList();
        List<double> recent = lastSecond.Count > 0 ? lastSecond : window;

        BenchmarkMetricSet windowStats = BenchmarkStatistics.Calculate(window, "Live");
        BenchmarkMetricSet recentStats = BenchmarkStatistics.Calculate(recent, "Live");

        return new LivePerformanceSnapshot(
            ProcessId: processId,
            LibraryItemId: libraryItemId,
            SwapChainAddress: busiest.Key,
            CurrentFps: Positive(recentStats.AverageFps),
            CurrentFrametimeMs: recent.Average(),
            OnePercentLowFps: Positive(windowStats.OnePercentLowFps),
            PointOnePercentLowFps: Positive(windowStats.PointOnePercentLowFps),
            SampleCount: samples.Count,
            CapturedAtUtc: DateTimeOffset.UtcNow);
    }

    private static double? Positive(double? value) => value > 0 ? value : null;
}
