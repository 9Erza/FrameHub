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
public sealed class BenchmarkPresentationTests
{
    [TestMethod]
    public void HistoryDisplay_IsFriendlyAndNeverUsesClrTypeName()
    {
        var item = new BenchmarkHistoryItemViewModel(CompletedEntry("game", "Game", 120), new LocalizationService(new SettingsService()));
        StringAssert.Contains(item.ComparisonDisplayText, "Game");
        StringAssert.Contains(item.ComparisonDisplayText, "120");
        Assert.IsFalse(item.ComparisonDisplayText.Contains(nameof(BenchmarkHistoryItemViewModel), StringComparison.Ordinal));
    }

    [TestMethod]
    public void FrameTypeWarning_HasEnglishAndPolishPresentationText()
    {
        const string key = "Benchmark.QualityIssue.frame_type_unavailable";
        string english = LocalizationService.Translate(key, "en");
        string polish = LocalizationService.Translate(key, "pl");
        StringAssert.Contains(english, "frame-type");
        StringAssert.Contains(polish, "typu klatki");
        Assert.AreNotEqual(english, polish);
    }

    [TestMethod]
    public void SameSessionComparison_IsRejectedButDistinctSameGameIsAccepted()
    {
        using BenchmarkViewModel vm = CreateComparisonVm();
        var first = new BenchmarkHistoryItemViewModel(CompletedEntry("game", "Game", 100), new LocalizationService(new SettingsService()));
        var second = new BenchmarkHistoryItemViewModel(CompletedEntry("game", "Game", 110), new LocalizationService(new SettingsService()));
        vm.ComparisonA = first;
        vm.ComparisonB = first;
        Assert.AreEqual(0, vm.ComparisonRows.Count);
        Assert.IsTrue(vm.CompareValidationText == LocalizationService.Translate("Benchmark.Compare.SameSession", "en")
            || vm.CompareValidationText == LocalizationService.Translate("Benchmark.Compare.SameSession", "pl"));
        vm.ComparisonB = second;
        Assert.IsTrue(vm.ComparisonRows.Count > 0);
    }

    [TestMethod]
    public void DifferentGameComparison_RemainsRejected()
    {
        using BenchmarkViewModel vm = CreateComparisonVm();
        vm.ComparisonA = new BenchmarkHistoryItemViewModel(CompletedEntry("a", "A", 100), new LocalizationService(new SettingsService()));
        vm.ComparisonB = new BenchmarkHistoryItemViewModel(CompletedEntry("b", "B", 100), new LocalizationService(new SettingsService()));
        Assert.AreEqual(0, vm.ComparisonRows.Count);
    }

    private static BenchmarkViewModel CreateComparisonVm() => new(new LocalizationService(new SettingsService()), new ComparisonRuntime(), engineProbe: () => (false, null, null));
    private static BenchmarkHistoryEntry CompletedEntry(string gameId, string name, double average) => new()
    {
        SessionDirectory = gameId,
        Metadata = new BenchmarkSessionMetadata { SessionId = Guid.NewGuid(), StartUtc = DateTime.UtcNow, Game = new BenchmarkTarget { LibraryItemId = gameId, DisplayName = name, LibrarySource = "Manual" }, Status = BenchmarkSessionStatus.Completed },
        Summary = new BenchmarkSummary { PrimaryPresentedMetrics = new BenchmarkMetricSet { AverageFps = average, OnePercentLowFps = average * .8, P99FrameTimeMs = 10 }, Quality = new BenchmarkQualityResult { Level = BenchmarkQualityLevel.Valid } }
    };
    private sealed class ComparisonRuntime : IBenchmarkRuntimeContext { public AppSettings Settings { get; } = new(); public List<ProcessProfile> Profiles { get; } = []; public string? LastAppliedProfile => null; public IBenchmarkCaptureCoordinator BenchmarkCoordinator { get; } = new BenchmarkCaptureCoordinator(); public void AddActivity(string message, string level = "Info") { } }
}
