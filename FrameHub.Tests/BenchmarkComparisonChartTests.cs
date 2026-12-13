using System.Text.Json;
using FrameHub.App.Services;
using FrameHub.App.ViewModels.Benchmark;
using FrameHub.Core.Logging;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Benchmarking;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class BenchmarkComparisonChartTests
{
    [TestMethod]
    public async Task LoadKeepsBothSeriesOnTheirOwnElapsedTimeAndClearDropsThem()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("framehub-compare-");
        try
        {
            var storage = new BenchmarkStorageService(Path.Combine(directory.FullName, "captures"));
            var localization = new LocalizationService(new SettingsService(Path.Combine(directory.FullName, "settings.json")));
            var chart = new BenchmarkComparisonChartViewModel(storage, localization, LoggerService.Instance);
            BenchmarkHistoryEntry first = CreateCapture(storage, directory, 7, 1000);
            BenchmarkHistoryEntry second = CreateCapture(storage, directory, 11, 1500);

            await chart.LoadAsync(first, second);

            Assert.IsTrue(chart.HasChart);
            Assert.AreEqual(7, chart.FirstPoints[0].FrameTimeMs);
            Assert.AreEqual(11, chart.SecondPoints[0].FrameTimeMs);
            Assert.IsTrue(chart.SecondPoints[^1].ElapsedSeconds > chart.FirstPoints[^1].ElapsedSeconds);
            Assert.IsTrue(chart.FirstPoints.Count <= 800 && chart.SecondPoints.Count <= 800);

            chart.Clear();

            Assert.AreEqual(0, chart.FirstPoints.Count);
            Assert.AreEqual(0, chart.SecondPoints.Count);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static BenchmarkHistoryEntry CreateCapture(
        BenchmarkStorageService storage, DirectoryInfo directory, double interval, int frames)
    {
        string path = Directory.CreateDirectory(Path.Combine(directory.FullName, "captures", Guid.NewGuid().ToString("N"))).FullName;
        var session = new BenchmarkSession
        {
            SessionDirectory = path,
            Metadata = new BenchmarkSessionMetadata
            {
                SessionId = Guid.NewGuid(),
                Game = new BenchmarkTarget { DisplayName = "Fixture", LibraryItemId = "comparison-fixture" },
                Process = new BenchmarkProcessIdentity { ProcessId = 7 },
                StartUtc = DateTime.UtcNow,
                Status = BenchmarkSessionStatus.Completed
            }
        };
        storage.SaveSession(session);
        storage.SaveSummary(session, new BenchmarkSummary
        {
            SessionId = session.Metadata.SessionId,
            PrimaryPresentedMetrics = new BenchmarkMetricSet { AverageFps = 1000 / interval }
        });
        var samples = Enumerable.Repeat(new BenchmarkFrameSample { ProcessId = 7, MsBetweenPresents = interval }, frames);
        File.WriteAllText(Path.Combine(path, session.Metadata.RawDataFile), JsonSerializer.Serialize(samples));
        return storage.EnumerateSessions().Sessions.Single(entry => entry.Metadata.SessionId == session.Metadata.SessionId);
    }
}
