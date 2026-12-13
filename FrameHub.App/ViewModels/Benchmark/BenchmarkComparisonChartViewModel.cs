using System.IO;
using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Logging;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services.Benchmarking;

namespace FrameHub.App.ViewModels.Benchmark;

/// <summary>Two reduced, read-only capture series for the active Comparison tab.</summary>
public sealed class BenchmarkComparisonChartViewModel(
    BenchmarkStorageService storage, LocalizationService localization, ILogger logger) : ViewModelBase
{
    private CancellationTokenSource? _pendingLoad;
    private (BenchmarkHistoryEntry First, BenchmarkHistoryEntry Second)? _selection;

    public IReadOnlyList<BenchmarkChartPoint> FirstPoints { get; private set; } = [];
    public IReadOnlyList<BenchmarkChartPoint> SecondPoints { get; private set; } = [];
    public bool HasChart => FirstPoints.Count > 0 && SecondPoints.Count > 0;
    public string Title => localization.T("Benchmark.Result.Chart");
    public string Message => HasReadError ? localization.T("Benchmark.Error.RawData") : string.Empty;
    private bool HasReadError { get; set; }

    public async Task LoadAsync(BenchmarkHistoryEntry first, BenchmarkHistoryEntry second)
    {
        if (_selection == (first, second)) return;
        Clear();
        _selection = (first, second);
        using var load = new CancellationTokenSource();
        _pendingLoad = load;

        try
        {
            var (pointsA, pointsB) = await Task.Run(
                () => (ReadPoints(first, load.Token), ReadPoints(second, load.Token)), load.Token);

            if (load.IsCancellationRequested) return;
            FirstPoints = pointsA;
            SecondPoints = pointsB;
            HasReadError = !HasChart;
            RefreshTexts();
        }
        catch (OperationCanceledException) when (load.IsCancellationRequested)
        {
            // The comparison selection changed or the page was closed.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            logger.Warn($"Benchmark comparison graph could not be loaded: {ex.Message}");
            if (load.IsCancellationRequested) return;
            HasReadError = true;
            RefreshTexts();
        }
        finally
        {
            if (ReferenceEquals(_pendingLoad, load)) _pendingLoad = null;
        }
    }

    public void Clear()
    {
        _pendingLoad?.Cancel();
        _pendingLoad = null;
        _selection = null;
        FirstPoints = [];
        SecondPoints = [];
        HasReadError = false;
        RefreshTexts();
    }

    public void RefreshTexts() => OnPropertyChanged(string.Empty);

    private IReadOnlyList<BenchmarkChartPoint> ReadPoints(BenchmarkHistoryEntry entry, CancellationToken token)
    {
        var frames = storage.StreamRawFrames(entry.SessionDirectory).Select(frame =>
        {
            token.ThrowIfCancellationRequested();
            return frame;
        });
        return BenchmarkChartData.DownsampleMinMax(BenchmarkChartData.BuildPresentedSeries(
            frames, entry.Metadata.Process.ProcessId, entry.Summary?.SelectedSwapChainAddress), 400);
    }
}
