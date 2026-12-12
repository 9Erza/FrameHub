using System.Diagnostics;
using FrameHub.App.Services;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Models;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Library;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>Uses only a process this test starts, with a mismatching path so nothing is ever closed.</summary>
[TestClass]
public sealed class TrustedTerminatorPinTests
{
    [TestMethod]
    public async Task Stop_HoldsTheExpectedInstancePinnedWhileItIsVerified()
    {
        string directory = Path.Combine(Path.GetTempPath(), "FrameHub.PinTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string executable = Path.Combine(directory, "ping.exe");
        File.WriteAllText(executable, "placeholder");
        using Process child = Process.Start(new ProcessStartInfo("ping", "-n 30 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!;
        try
        {
            var pins = new List<ProcessInstanceKey>();
            var pin = new PinHandle();
            var terminator = new SystemTrustedProcessTerminator(key => { pins.Add(key); return pin; });
            var item = new LibraryItem { Id = "ping", DisplayName = "Ping", Type = LibraryItemType.BackgroundApp, IsEnabled = true, AllowRemoteControl = true, ProcessName = "ping", ExecutablePath = executable };
            var expected = new LibraryProcessIdentity { ProcessId = child.Id, StartTimeUtc = child.StartTime.ToUniversalTime(), ProcessName = "ping", ExecutablePath = executable };

            bool stopped = await terminator.StopAsync(item, expected, CancellationToken.None);

            Assert.IsFalse(stopped);
            Assert.IsFalse(child.HasExited);
            Assert.AreEqual(new ProcessInstanceKey(child.Id, expected.StartTimeUtc), pins.Single());
            Assert.IsTrue(pin.Disposed);
        }
        finally
        {
            child.Kill();
            child.WaitForExit(5000);
            Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class PinHandle : IDisposable
    {
        public bool Disposed { get; private set; }
        public void Dispose() => Disposed = true;
    }
}
