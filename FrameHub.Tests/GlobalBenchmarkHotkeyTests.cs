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
public sealed class GlobalBenchmarkHotkeyTests
{
    [TestMethod]
    public void GestureParsingFormatting_RequiresSafeCombination()
    {
        Assert.IsTrue(BenchmarkHotkeyGesture.TryCreate(Key.B, ModifierKeys.Control | ModifierKeys.Shift, out BenchmarkHotkeyGesture gesture));
        Assert.AreEqual("Ctrl + Shift + B", gesture.ToString());
        Assert.IsFalse(BenchmarkHotkeyGesture.TryCreate(Key.LeftCtrl, ModifierKeys.Control, out _));
        Assert.IsFalse(BenchmarkHotkeyGesture.TryCreate(Key.B, ModifierKeys.None, out _));
        Assert.IsTrue(BenchmarkHotkeyGesture.TryCreate(Key.F9, ModifierKeys.None, out _));
    }

    [TestMethod]
    public void SettingsJson_RetainsHotkeyConfiguration()
    {
        var settings = new AppSettings { BenchmarkHotkeyEnabled = true, BenchmarkHotkeyModifiers = (uint)(GlobalHotkeyModifiers.Control | GlobalHotkeyModifiers.Shift), BenchmarkHotkeyVirtualKey = 0x42 };
        AppSettings restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.IsTrue(restored.BenchmarkHotkeyEnabled);
        Assert.AreEqual(settings.BenchmarkHotkeyModifiers, restored.BenchmarkHotkeyModifiers);
        Assert.AreEqual(0x42, restored.BenchmarkHotkeyVirtualKey);
    }

    [TestMethod]
    public void RegistrationSuccess_ChangesAndDisposeUnregisterSafely()
    {
        var native = new FakeHotkeyNative(true);
        var service = new GlobalHotkeyService(new IntPtr(123), native);
        var first = new BenchmarkHotkeyGesture(GlobalHotkeyModifiers.Control, 0x42);
        var second = new BenchmarkHotkeyGesture(GlobalHotkeyModifiers.Alt, 0x43);
        Assert.IsTrue(service.UpdateRegistration(first));
        Assert.IsTrue(service.UpdateRegistration(second));
        Assert.AreEqual(1, native.UnregisterCalls);
        service.Dispose();
        Assert.AreEqual(2, native.UnregisterCalls);
    }

    [TestMethod]
    public void RegistrationFailure_IsTypedStateAndDoesNotAttemptUnregister()
    {
        var native = new FakeHotkeyNative(false);
        using var service = new GlobalHotkeyService(new IntPtr(123), native);
        Assert.IsFalse(service.UpdateRegistration(new BenchmarkHotkeyGesture(GlobalHotkeyModifiers.Control, 0x42)));
        Assert.IsNull(service.RegisteredGesture);
        Assert.AreEqual(0, native.UnregisterCalls);
    }

    private sealed class FakeHotkeyNative(bool result) : IGlobalHotkeyNative
    {
        public int UnregisterCalls { get; private set; }
        public bool Register(IntPtr windowHandle, int id, uint modifiers, uint virtualKey) => result;
        public bool Unregister(IntPtr windowHandle, int id) { UnregisterCalls++; return true; }
    }
}
