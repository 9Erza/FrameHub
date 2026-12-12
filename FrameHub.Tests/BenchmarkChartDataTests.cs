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
public sealed class BenchmarkChartDataTests
{
    [TestMethod]
    public void PresentedSeries_UsesCumulativePositiveIntervalsForExactTarget()
    {
        IReadOnlyList<BenchmarkChartPoint> points = BenchmarkChartData.BuildPresentedSeries([
            Frame(7, "0x1", 10), Frame(8, "0x1", 99), Frame(7, "0x2", 50), Frame(7, "0x1", -1), Frame(7, "0x1", 20)], 7, "0x1");
        CollectionAssert.AreEqual(new[] { 0.01, 0.03 }, points.Select(p => p.ElapsedSeconds).ToArray());
    }

    [TestMethod]
    public void Downsampling_PreservesLargeSpikeAndChronology()
    {
        var input = Enumerable.Range(0, 1000).Select(i => new BenchmarkChartPoint(i / 100.0, i == 455 ? 250 : 10 + i % 3)).ToList();
        IReadOnlyList<BenchmarkChartPoint> result = BenchmarkChartData.DownsampleMinMax(input, 50);
        Assert.IsTrue(result.Any(point => point.FrameTimeMs == 250));
        Assert.IsTrue(result.Zip(result.Skip(1)).All(pair => pair.First.ElapsedSeconds <= pair.Second.ElapsedSeconds));
    }

    [TestMethod]
    public void Downsampling_RejectsInvalidBucketCount() => Assert.ThrowsException<ArgumentOutOfRangeException>(() => BenchmarkChartData.DownsampleMinMax([], 0));
    private static BenchmarkFrameSample Frame(int pid, string chain, double interval) => new() { ProcessId = pid, SwapChainAddress = chain, MsBetweenPresents = interval };
}
