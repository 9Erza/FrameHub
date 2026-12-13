using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.App.ViewModels.Library;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services.Benchmarking;
using FrameHub.Core.Services.Library;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>The library table shows the profile and the newest capture of each game.</summary>
[TestClass]
public sealed class LibraryTableTests
{
    private string _directory = null!;

    [TestInitialize]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "FrameHub.LibraryTableTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [TestCleanup]
    public void Cleanup()
    {
        try { Directory.Delete(_directory, recursive: true); } catch (IOException) { }
    }

    [TestMethod]
    public void CpuSelection_IsNamedAfterThePresets()
    {
        // Two P-cores with two threads each, then two E-cores.
        CoreInfo[] cores =
        [
            new() { Index = 0, CoreIndex = 0 }, new() { Index = 1, CoreIndex = 0, IsThread = true },
            new() { Index = 2, CoreIndex = 1 }, new() { Index = 3, CoreIndex = 1, IsThread = true },
            new() { Index = 4, CoreIndex = 2, IsECore = true }, new() { Index = 5, CoreIndex = 3, IsECore = true },
        ];

        Assert.AreEqual(("Library.Cpu.All", 6), Describe(0b111111, cores));
        Assert.AreEqual(("Library.Cpu.NoSmt", 4), Describe(0b110101, cores));
        Assert.AreEqual(("Library.Cpu.PCores", 2), Describe(0b001111, cores));
        Assert.AreEqual(("Library.Cpu.Threads", 2), Describe(0b000011, cores));
        Assert.AreEqual(("Library.Cpu.PriorityOnly", 0), Describe(0, cores));
        Assert.AreEqual(("Library.Cpu.PriorityOnly", 0),
            CpuSelectionLabel.Describe(new ProcessProfile { AffinityMask = 0b11, ApplyCoreOptimization = false }, cores));
    }

    [TestMethod]
    public void NewestCapture_CountsOnlyCompletedSessionsWithAResult()
    {
        var older = Entry("doom", 2, BenchmarkSessionStatus.Completed, 120);
        var newer = Entry("doom", 5, BenchmarkSessionStatus.Completed, 144);
        var failed = Entry("doom", 9, BenchmarkSessionStatus.Failed, 10);
        var empty = Entry("quake", 9, BenchmarkSessionStatus.Completed, null);

        var newest = LibraryLastCapture.NewestPerGame([older, failed, newer, empty]);

        Assert.AreEqual(1, newest.Count);
        Assert.AreEqual(144, newest["DOOM"].AverageFps);
    }

    [TestMethod]
    public async Task Table_ReadsTheHistory_AndRemembersTheChoice()
    {
        var storage = new BenchmarkStorageService(Path.Combine(_directory, "benchmarks"));
        var session = storage.CreateSession(
            new BenchmarkTarget { LibraryItemId = "doom", DisplayName = "Doom" },
            new BenchmarkProcessIdentity { ProcessId = 1, ProcessName = "doom" }, "1.0", new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Utc));
        session.Metadata.Status = BenchmarkSessionStatus.Completed;
        storage.SaveSession(session);
        storage.SaveSummary(session, new BenchmarkSummary { PrimaryPresentedMetrics = new BenchmarkMetricSet { AverageFps = 141.6 } });

        var library = new LibraryService(Path.Combine(_directory, "library.json"));
        library.SaveItems(
        [
            new LibraryItem { Id = "doom", DisplayName = "Doom", ProcessName = "doom", Type = LibraryItemType.Game },
            new LibraryItem { Id = "quake", DisplayName = "Quake", ProcessName = "quake", Type = LibraryItemType.Game },
        ]);
        string settings = Path.Combine(_directory, "settings.json");

        using (var runtime = new AppRuntimeService(settings))
        {
            using var view = new LibraryViewModel(new LocalizationService(runtime.SettingsService), runtime, library) { CaptureStorage = storage };
            Assert.IsTrue(view.IsGridView);
            Assert.AreEqual("—", view.Items.Single(item => item.Id == "doom").AverageFpsText, "The grid must not read the history.");

            view.ShowTableCommand.Execute(null);
            await view.CaptureHistoryTask;

            var doom = view.Items.Single(item => item.Id == "doom");
            var quake = view.Items.Single(item => item.Id == "quake");
            Assert.AreEqual("142", doom.AverageFpsText);
            Assert.AreNotEqual("—", doom.LastCaptureText);
            Assert.AreEqual(("—", "—", "Ready"), (quake.AverageFpsText, quake.CpuColumnText, quake.StatusColumnText));
        }

        using var reopened = new AppRuntimeService(settings);
        Assert.IsTrue(reopened.Settings.LibraryTableView);
    }

    private static (string Key, int Count) Describe(long mask, CoreInfo[] cores) =>
        CpuSelectionLabel.Describe(new ProcessProfile { AffinityMask = mask, ApplyCoreOptimization = true }, cores);

    private static BenchmarkHistoryEntry Entry(string game, int day, BenchmarkSessionStatus status, double? fps) => new()
    {
        SessionDirectory = string.Empty,
        Metadata = new BenchmarkSessionMetadata
        {
            Game = new BenchmarkTarget { LibraryItemId = game },
            StartUtc = new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc),
            Status = status,
        },
        Summary = new BenchmarkSummary { PrimaryPresentedMetrics = new BenchmarkMetricSet { AverageFps = fps } },
    };
}
