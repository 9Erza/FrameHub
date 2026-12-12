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
public sealed class BenchmarkComparisonTests
{
    [TestMethod]
    public void PercentageDelta_UsesDocumentedFormula() => Assert.AreEqual(25, BenchmarkComparisonService.CalculatePercentageDelta(80, 100));
    [TestMethod]
    public void PercentageDelta_RejectsZeroNullAndNonFinite()
    {
        Assert.IsNull(BenchmarkComparisonService.CalculatePercentageDelta(0, 1));
        Assert.IsNull(BenchmarkComparisonService.CalculatePercentageDelta(null, 1));
        Assert.IsNull(BenchmarkComparisonService.CalculatePercentageDelta(double.NaN, 1));
    }
    [TestMethod]
    public void Compare_ProvidesFpsAndFrametimeDirections()
    {
        IReadOnlyList<BenchmarkComparisonMetric> values = BenchmarkComparisonService.Compare(Entry("game", 100, 10), Entry("game", 110, 9));
        Assert.AreEqual(BenchmarkMetricDirection.HigherIsBetter, values.Single(v => v.Key == "average_fps").Direction);
        Assert.AreEqual(BenchmarkMetricDirection.LowerIsBetter, values.Single(v => v.Key == "p99_frame_time").Direction);
    }
    [TestMethod]
    public void Compare_RejectsDifferentGames() => Assert.ThrowsException<BenchmarkException>(() => BenchmarkComparisonService.Compare(Entry("a", 1, 1), Entry("b", 1, 1)));

    private static BenchmarkHistoryEntry Entry(string id, double average, double p99) => new()
    {
        SessionDirectory = id,
        Metadata = new BenchmarkSessionMetadata { SessionId = Guid.NewGuid(), Game = new BenchmarkTarget { LibraryItemId = id, DisplayName = id, LibrarySource = "Manual" }, Status = BenchmarkSessionStatus.Completed },
        Summary = new BenchmarkSummary { PrimaryPresentedMetrics = new BenchmarkMetricSet { AverageFps = average, P99FrameTimeMs = p99 } }
    };
}
