using FrameHub.App.Controls;
using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Benchmarking;
using FrameHub.Core.Services.Library;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class DashboardTests
{
    private string _directory = string.Empty;

    [TestInitialize]
    public void Setup() => _directory = Directory.CreateTempSubdirectory("fh-dashboard-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_directory, true);

    [TestMethod]
    public void LinkedProfile_PrefersTheStoredId_AndNeverMatchesAnotherPath()
    {
        var item = new LibraryItem { Id = "game", ProcessName = "game.exe", ExecutablePath = @"C:\A\game.exe", LinkedProfileId = "second" };
        var samePath = new ProcessProfile { Id = "first", ProcessName = "game.exe", ExecutablePath = @"C:\A\game.exe" };
        var linked = new ProcessProfile { Id = "second", ProcessName = "other.exe" };
        var otherPath = new ProcessProfile { Id = "third", ProcessName = "game.exe", ExecutablePath = @"C:\B\game.exe" };

        Assert.AreSame(linked, ProfileService.FindLinked([samePath, linked], item));
        item.LinkedProfileId = null;
        Assert.AreSame(samePath, ProfileService.FindLinked([otherPath, samePath], item));
        Assert.IsNull(ProfileService.FindLinked([otherPath], item));
    }

    [TestMethod]
    public void FrametimeScale_StepsInMultiplesOfEightMilliseconds()
    {
        Assert.AreEqual(8, FrametimeChart.GridStep(12));
        Assert.AreEqual(8, FrametimeChart.GridStep(24));
        Assert.AreEqual(16, FrametimeChart.GridStep(25));
        Assert.AreEqual(16, FrametimeChart.GridStep(40));
    }

    [TestMethod]
    public void HeroArt_AcceptsOnlyNumericAppIds()
    {
        string cache = Path.Combine(_directory, "appcache", "librarycache", "730");
        Directory.CreateDirectory(cache);
        File.WriteAllBytes(Path.Combine(cache, "library_hero.jpg"), [0]);

        Assert.AreEqual(Path.Combine(cache, "library_hero.jpg"), SteamLibraryScanner.FindArtPath("730", [_directory], SteamLibraryArt.Hero));
        Assert.IsNull(SteamLibraryScanner.FindArtPath("..\\730", [_directory], SteamLibraryArt.Hero));
        Assert.IsNull(SteamLibraryScanner.FindArtPath("570", [_directory], SteamLibraryArt.Hero));
    }

    [TestMethod]
    public async Task LatestCapture_ShowsItsNumbers_AndAReducedFrametimeLine()
    {
        var storage = new BenchmarkStorageService(Path.Combine(_directory, "benchmarks"));
        string folder = Directory.CreateDirectory(Path.Combine(_directory, "benchmarks", "game", "session")).FullName;
        var session = new BenchmarkSession
        {
            SessionDirectory = folder,
            Metadata = new BenchmarkSessionMetadata
            {
                SessionId = Guid.NewGuid(),
                Game = new BenchmarkTarget { DisplayName = "Game One", LibraryItemId = "game" },
                Process = new BenchmarkProcessIdentity { ProcessId = 7 },
                StartUtc = DateTime.UtcNow,
                Status = BenchmarkSessionStatus.Completed,
            },
        };
        storage.SaveSession(session);
        string raw = Path.Combine(session.SessionDirectory, session.Metadata.RawDataFile);
        File.WriteAllText(raw, "[" + string.Join(",", Enumerable.Range(0, 2000).Select(i =>
            System.Text.Json.JsonSerializer.Serialize(new BenchmarkFrameSample { ProcessId = 7, MsBetweenPresents = i == 1000 ? 40 : 7 }))) + "]");
        storage.SaveSummary(session, new BenchmarkSummary
        {
            SessionId = session.Metadata.SessionId,
            PrimaryPresentedMetrics = new BenchmarkMetricSet { AverageFps = 142.4, OnePercentLowFps = 96 },
        });

        var settings = new SettingsService(Path.Combine(_directory, "settings.json"));
        settings.SaveSettings(new AppSettings { Language = "en" });
        var capture = new DashboardCaptureViewModel(new LocalizationService(settings)) { Storage = storage };
        await capture.RefreshAsync();

        Assert.IsTrue(capture.HasCapture);
        Assert.AreEqual("142", capture.Average);
        Assert.AreEqual("—", capture.PointOnePercentLow);
        StringAssert.StartsWith(capture.Caption, "Game One · ");
        Assert.IsTrue(capture.HasChart);
        Assert.IsTrue(capture.Points.Count <= 800, "The line keeps at most a minimum and maximum per bucket.");
        Assert.AreEqual(40, capture.Points.Max(point => point.FrameTimeMs), "A spike must survive the reduction.");
    }
}
