using System.Text;
using System.Text.Json;
using FrameHub.Core.Models.Benchmarking;
using FrameHub.Core.Services.Benchmarking;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class BenchmarkRawFrameFileTests
{
    /// <summary>Stored captures must stay readable however their UTF-8 file was written.</summary>
    [DataTestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LoadRawFrames_ReadsAStoredFileWithOrWithoutAByteOrderMark(bool byteOrderMark)
    {
        string root = Path.Combine(Path.GetTempPath(), "FrameHub.RawFrameTests", Guid.NewGuid().ToString("N"));
        try
        {
            var storage = new BenchmarkStorageService(root);
            BenchmarkSession session = storage.CreateSession(
                new BenchmarkTarget { LibraryItemId = "game", LibrarySource = "Manual", DisplayName = "Game" },
                new BenchmarkProcessIdentity { ProcessId = 7, ProcessName = "game", StartTimeUtc = DateTime.UtcNow },
                "test", DateTime.UtcNow);
            BenchmarkFrameSample[] frames = [new() { ProcessId = 7, SwapChainAddress = "0x1", MsBetweenPresents = 16.6, Application = "Gra ą" }];
            File.WriteAllText(session.RawDataPath, JsonSerializer.Serialize(frames), new UTF8Encoding(byteOrderMark));

            BenchmarkFrameSample loaded = storage.LoadRawFrames(session.SessionDirectory).Single();

            Assert.AreEqual(16.6, loaded.MsBetweenPresents);
            Assert.AreEqual("Gra ą", loaded.Application);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
