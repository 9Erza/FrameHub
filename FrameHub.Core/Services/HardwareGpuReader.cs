using LibreHardwareMonitor.Hardware;

namespace FrameHub.Core.Services;

/// <summary>The sensors of one graphics adapter, as read during a single poll.</summary>
public sealed record GpuSensors(HardwareType Type, IReadOnlyList<IHardwareSensorData> Sensors, string Name = "");

/// <summary>Maps graphics adapter sensors to <see cref="HardwareMetrics"/>.</summary>
public static class HardwareGpuReader
{
    /// <summary>
    /// Writes the values of one adapter. With several adapters the one with the most dedicated
    /// memory is used, so an integrated GPU does not hide a graphics card (the sensor library
    /// enumerates Intel adapters last). On equal memory a non-Intel adapter is preferred.
    /// </summary>
    public static void ApplyPrimary(HardwareMetrics metrics, IReadOnlyList<GpuSensors> adapters)
    {
        // OrderBy is stable: equal adapters keep their enumeration order and the last one wins.
        GpuSensors? primary = adapters
            .OrderBy(a => HardwareSensorReader.ReadGpuVramBytes(a.Sensors).TotalBytes ?? 0)
            .ThenBy(a => a.Type != HardwareType.GpuIntel)
            .LastOrDefault();
        if (primary == null) return;
        metrics.GpuName = primary.Name;
        Apply(metrics, primary.Sensors);
    }

    private static void Apply(HardwareMetrics metrics, IReadOnlyList<IHardwareSensorData> sensors)
    {
        metrics.GpuLoad = ValueOf(sensors, SensorType.Load, "Core");
        metrics.GpuTemp = sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature && s.Name == "GPU Core")?.Value
            ?? ValueOf(sensors, SensorType.Temperature);
        metrics.GpuHotSpot = ValueOf(sensors, SensorType.Temperature, "Hot Spot");
        metrics.GpuVramTemp = ValueOf(sensors, SensorType.Temperature, "Memory");
        metrics.GpuCoreClock = ValueOf(sensors, SensorType.Clock, "Core");
        metrics.GpuMemClock = ValueOf(sensors, SensorType.Clock, "Memory");
        metrics.GpuPower = ValueOf(sensors, SensorType.Power);

        var (usedBytes, totalBytes) = HardwareSensorReader.ReadGpuVramBytes(sensors);
        metrics.VramUsedBytes = usedBytes;
        metrics.VramTotalBytes = totalBytes;

        float? memoryLoad = sensors.FirstOrDefault(s => s.SensorType == SensorType.Load && s.Name.Contains("Memory"))?.Value;
        metrics.VramUsagePct = HardwareSensorReader.CalculateVramUsagePercentage(usedBytes, totalBytes, memoryLoad);
    }

    private static float ValueOf(IReadOnlyList<IHardwareSensorData> sensors, SensorType type, string namePart = "") =>
        sensors.FirstOrDefault(s => s.SensorType == type && s.Name.Contains(namePart))?.Value ?? 0;
}
