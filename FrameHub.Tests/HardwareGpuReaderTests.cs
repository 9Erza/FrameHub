using FrameHub.Core.Services;
using LibreHardwareMonitor.Hardware;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class HardwareGpuReaderTests
{
    [TestMethod]
    public void IntegratedIntelAdapterEnumeratedLast_DoesNotHideTheGraphicsCard()
    {
        HardwareMetrics metrics = Read(
            Adapter(HardwareType.GpuNvidia, load: 87, totalMb: 12288),
            Adapter(HardwareType.GpuIntel, load: 1, totalMb: 128));

        Assert.AreEqual(87, metrics.GpuLoad);
        Assert.AreEqual(12288L * 1024 * 1024, metrics.VramTotalBytes);
    }

    [TestMethod]
    public void AdapterWithTheMostDedicatedMemory_IsUsedRegardlessOfOrder()
    {
        HardwareMetrics metrics = Read(
            Adapter(HardwareType.GpuIntel, load: 64, totalMb: 8192),
            Adapter(HardwareType.GpuAmd, load: 2, totalMb: 512));

        Assert.AreEqual(64, metrics.GpuLoad);
    }

    [TestMethod]
    public void WithoutReportedMemory_ANonIntelAdapterIsPreferred()
    {
        HardwareMetrics metrics = Read(
            Adapter(HardwareType.GpuNvidia, load: 55, totalMb: 0),
            Adapter(HardwareType.GpuIntel, load: 3, totalMb: 0));

        Assert.AreEqual(55, metrics.GpuLoad);
    }

    [TestMethod]
    public void SingleAdapter_MapsItsSensors()
    {
        HardwareMetrics metrics = Read(new GpuSensors(HardwareType.GpuAmd,
        [
            new HardwareSensorData("GPU Core", SensorType.Load, 40),
            new HardwareSensorData("GPU Hot Spot", SensorType.Temperature, 81),
            new HardwareSensorData("GPU Core", SensorType.Temperature, 66),
            new HardwareSensorData("GPU Memory", SensorType.Temperature, 70),
            new HardwareSensorData("GPU Core", SensorType.Clock, 2500),
            new HardwareSensorData("GPU Memory", SensorType.Clock, 1200),
            new HardwareSensorData("GPU Package", SensorType.Power, 210)
        ]));

        Assert.AreEqual(40, metrics.GpuLoad);
        Assert.AreEqual(66, metrics.GpuTemp);
        Assert.AreEqual(81, metrics.GpuHotSpot);
        Assert.AreEqual(70, metrics.GpuVramTemp);
        Assert.AreEqual(2500, metrics.GpuCoreClock);
        Assert.AreEqual(1200, metrics.GpuMemClock);
        Assert.AreEqual(210, metrics.GpuPower);
    }

    private static HardwareMetrics Read(params GpuSensors[] adapters)
    {
        var metrics = new HardwareMetrics();
        HardwareGpuReader.ApplyPrimary(metrics, adapters);
        return metrics;
    }

    private static GpuSensors Adapter(HardwareType type, float load, float totalMb) => new(type,
    [
        new HardwareSensorData("GPU Core", SensorType.Load, load),
        new HardwareSensorData("GPU Memory Total", SensorType.SmallData, totalMb)
    ]);
}
