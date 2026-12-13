using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Logging;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services.Benchmarking;

namespace FrameHub.App.ViewModels;

/// <summary>
/// The newest completed capture: its headline numbers and a reduced frametime line. History is read
/// off the UI thread; raw frames are read once per capture and only the reduced line is kept.
/// </summary>
public sealed class DashboardCaptureViewModel : ViewModelBase
{
    private const int ChartBuckets = 400;

    private readonly LocalizationService _localization;
    private BenchmarkHistoryEntry? _latest;
    private Guid _chartSession;
    private bool _refreshing;

    public DashboardCaptureViewModel(LocalizationService localization) => _localization = localization;

    /// <summary>Where captures are read from; replaced by tests.</summary>
    internal BenchmarkStorageService Storage { get; init; } = new();

    public bool HasCapture => _latest is not null;
    public bool HasNoCapture => !HasCapture;
    public string Title => _localization.T("Dashboard.Benchmark.Title");
    public string EmptyTitle => _localization.T("Dashboard.Benchmark.Empty");
    public string EmptyText => _localization.T("Dashboard.Benchmark.EmptyDetail");
    public string AverageLabel => _localization.T("Dashboard.Benchmark.Average");
    public string OnePercentLabel => _localization.T("Benchmark.Metric.one_percent_low");
    public string PointOnePercentLabel => _localization.T("Benchmark.Metric.point_one_percent_low");
    public string FrameTimeLabel => _localization.T("Dashboard.Benchmark.FrameTime");

    private BenchmarkMetricSet? Metrics => _latest?.Summary?.PrimaryPresentedMetrics;
    public string Average => Fps(Metrics?.AverageFps);
    public string OnePercentLow => Fps(Metrics?.OnePercentLowFps);
    public string PointOnePercentLow => Fps(Metrics?.PointOnePercentLowFps);

    public string Caption => _latest is null ? string.Empty
        : $"{_latest.Metadata.Game.DisplayName} · {_latest.Metadata.StartUtc.ToLocalTime().ToString("g", _localization.UiCulture)}";

    public string DateText => _latest is null ? string.Empty : _latest.Metadata.StartUtc.ToLocalTime().ToString("g", _localization.UiCulture);

    public IReadOnlyList<BenchmarkChartPoint> Points { get; private set; } = [];
    public bool HasChart => Points.Count > 0;

    public void RefreshTexts() => OnPropertyChanged(string.Empty);

    public async Task RefreshAsync()
    {
        if (_refreshing) return;
        _refreshing = true;
        try
        {
            _latest = await Task.Run(() => Storage.EnumerateSessions().Sessions.FirstOrDefault(entry =>
                entry.Metadata.Status == BenchmarkSessionStatus.Completed && entry.Summary?.PrimaryPresentedMetrics is not null));
            await RefreshChartAsync();
            OnPropertyChanged(string.Empty);
        }
        catch (Exception ex)
        {
            // Unreadable history leaves the card as it was.
            LoggerService.Instance.Warn($"Latest benchmark could not be read: {ex.Message}");
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task RefreshChartAsync()
    {
        if (_latest is not { Summary: { } summary } latest)
        {
            _chartSession = default;
            Points = [];
            return;
        }

        if (latest.Metadata.SessionId == _chartSession && HasChart) return;

        _chartSession = latest.Metadata.SessionId;
        Points = [];
        Points = await Task.Run(() => BenchmarkChartData.DownsampleMinMax(
            BenchmarkChartData.BuildPresentedSeries(
                Storage.StreamRawFrames(latest.SessionDirectory), latest.Metadata.Process.ProcessId, summary.SelectedSwapChainAddress),
            ChartBuckets));
    }

    private string Fps(double? value) => value?.ToString("0", _localization.UiCulture) ?? "—";
}
