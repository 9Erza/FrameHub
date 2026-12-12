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
public sealed class BenchmarkGameDetectionTests
{
    [TestMethod]
    public void NoProcesses_ReturnsNoGames() => Assert.AreEqual(0, Detect([], Game("one", @"C:\Games\one.exe")).Count);

    [TestMethod]
    public void ExactPath_SelectsOnlyConfiguredGame()
    {
        IReadOnlyList<BenchmarkRunningGame> found = Detect([new(42, "one", @"C:\Games\one.exe", DateTime.UtcNow)], Game("one", @"C:\Games\one.exe"), Game("two", @"C:\Games\two.exe"));
        Assert.AreEqual("one", found.Single().LibraryItem.Id);
        Assert.AreEqual(42, found.Single().Process.ProcessId);
    }

    [TestMethod]
    public void PathlessUniqueName_IsAccepted()
    {
        IReadOnlyList<BenchmarkRunningGame> found = Detect([new(42, "one", null, DateTime.UtcNow)], Game("one", @"C:\Games\one.exe"));
        Assert.AreEqual(BenchmarkProcessPathResolution.Unavailable, found.Single().Process.ExecutablePathResolution);
    }

    [TestMethod]
    public void PathlessAmbiguousName_IsNeverGuessed()
    {
        IReadOnlyList<BenchmarkRunningGame> found = Detect([new(42, "game", null, DateTime.UtcNow)], Game("a", @"C:\A\game.exe"), Game("b", @"D:\B\game.exe"));
        Assert.AreEqual(0, found.Count);
    }

    private static IReadOnlyList<BenchmarkRunningGame> Detect(IReadOnlyList<BenchmarkProcessSnapshot> processes, params LibraryItem[] games) =>
        new BenchmarkGameDetectionService(new FakeProcesses(processes)).Detect(games);
    private static LibraryItem Game(string id, string path) => new() { Id = id, DisplayName = id, ExecutablePath = path, ProcessName = Path.GetFileNameWithoutExtension(path), Type = LibraryItemType.Game, IsEnabled = true };
    private sealed class FakeProcesses(IReadOnlyList<BenchmarkProcessSnapshot> processes) : IBenchmarkProcessSnapshotProvider { public IReadOnlyList<BenchmarkProcessSnapshot> GetProcesses() => processes; }
}
