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
public sealed class BenchmarkHistoryStorageTests
{
    private string _root = null!;
    [TestInitialize] public void Initialize() => _root = Path.Combine(Path.GetTempPath(), "FrameHubTests", Guid.NewGuid().ToString("N"));
    [TestCleanup] public void Cleanup() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    [TestMethod]
    public void Enumerate_LoadsCompletedSchemaV1Summary()
    {
        BenchmarkStorageService storage = new(_root);
        BenchmarkSession session = Create(storage, BenchmarkSessionStatus.Completed);
        storage.SaveSummary(session, new BenchmarkSummary { SessionId = session.Metadata.SessionId, PrimaryPresentedMetrics = new BenchmarkMetricSet { AverageFps = 120 } });
        BenchmarkHistoryEntry entry = storage.EnumerateSessions().Sessions.Single();
        Assert.AreEqual(1, entry.Metadata.SchemaVersion);
        Assert.AreEqual(120, entry.Summary!.PrimaryPresentedMetrics!.AverageFps);
    }

    [TestMethod]
    public void Enumerate_IncludesFailedAndCancelledWithoutInventingSummary()
    {
        BenchmarkStorageService storage = new(_root);
        Create(storage, BenchmarkSessionStatus.Failed);
        Create(storage, BenchmarkSessionStatus.Cancelled);
        Assert.IsTrue(storage.EnumerateSessions().Sessions.All(entry => entry.Summary is null));
    }

    [TestMethod]
    public void CorruptSession_DoesNotBreakValidHistory()
    {
        BenchmarkStorageService storage = new(_root);
        Create(storage, BenchmarkSessionStatus.Cancelled);
        string bad = Path.Combine(_root, "bad"); Directory.CreateDirectory(bad); File.WriteAllText(Path.Combine(bad, BenchmarkFormat.SessionFileName), "{");
        BenchmarkHistoryResult result = storage.EnumerateSessions();
        Assert.AreEqual(1, result.Sessions.Count);
        Assert.AreEqual(1, result.Warnings.Count);
    }

    [TestMethod]
    public void MissingCompletedSummary_IsRepresentedAsReadError()
    {
        BenchmarkStorageService storage = new(_root); Create(storage, BenchmarkSessionStatus.Completed);
        Assert.IsNotNull(storage.EnumerateSessions().Sessions.Single().ReadError);
    }

    [TestMethod]
    public void Delete_IsSafeAndRejectsOutOfRoot()
    {
        BenchmarkStorageService storage = new(_root); BenchmarkSession session = Create(storage, BenchmarkSessionStatus.Cancelled);
        storage.DeleteSession(session.SessionDirectory);
        Assert.IsFalse(Directory.Exists(session.SessionDirectory));
        Assert.ThrowsException<InvalidOperationException>(() => storage.DeleteSession(Path.GetTempPath()));
    }

    private static BenchmarkSession Create(BenchmarkStorageService storage, BenchmarkSessionStatus status)
    {
        BenchmarkSession session = storage.CreateSession(new BenchmarkTarget { LibraryItemId = Guid.NewGuid().ToString("N"), DisplayName = "Game", LibrarySource = "Manual" }, new BenchmarkProcessIdentity { ProcessId = 1, ProcessName = "game", StartTimeUtc = DateTime.UtcNow }, "0.6.0", DateTime.UtcNow);
        session.Metadata.Status = status; storage.SaveSession(session); return session;
    }
}
