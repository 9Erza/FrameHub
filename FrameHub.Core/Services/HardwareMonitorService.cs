using FrameHub.Core.Helpers;
using System;
using System.Collections.Generic;
using System.Linq;
using LibreHardwareMonitor.Hardware;
using FrameHub.Core.Logging;

namespace FrameHub.Core.Services
{
    /// <summary>
    /// Sensor-backend contract consumed by the App runtime so hardware lifecycle stays testable
    /// without opening a real LibreHardwareMonitor Computer.
    /// </summary>
    public interface IHardwareMonitorBackend : IDisposable
    {
        bool IsInitialized { get; }
        void Configure(bool enableStorageSensors);
        void Start();
        void Stop(bool closeSensors = false);
        HardwareMetrics GetAllMetrics();
    }

    /// <summary>
    /// Lazy hardware monitor. LibreHardwareMonitor is opened only when metrics are actually requested.
    /// </summary>
    public class HardwareMonitorService : IHardwareMonitorBackend
    {
        private Computer? _computer;
        private readonly ILogger _logger;
        private bool _disposed;
        private bool _enableStorageSensors;
        private bool _cpuSensorsLogged;

        public HardwareMonitorService(bool enableStorageSensors = false, ILogger? logger = null)
        {
            _logger = logger ?? LoggerService.Instance;
            _enableStorageSensors = enableStorageSensors;
        }

        public bool IsInitialized => _computer != null;

        public void Configure(bool enableStorageSensors)
        {
            if (_enableStorageSensors == enableStorageSensors) return;
            _enableStorageSensors = enableStorageSensors;

            if (_computer != null)
            {
                DisposeComputer();
            }
        }

        public void Start()
        {
            EnsureInitialized();
        }

        public void Stop(bool closeSensors = false)
        {
            if (closeSensors)
            {
                DisposeComputer();
            }
        }

        private void EnsureInitialized()
        {
            if (_computer != null || _disposed) return;

            _computer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMemoryEnabled = true,
                IsStorageEnabled = _enableStorageSensors
            };

            _computer.Open();
            _logger.Info($"HardwareMonitorService initialized. Storage sensors: {_enableStorageSensors}");
        }

        public HardwareMetrics GetAllMetrics()
        {
            EnsureInitialized();
            var metrics = new HardwareMetrics();
            if (_computer == null) return metrics;

            var gpus = new List<GpuSensors>();
            foreach (var hardware in _computer.Hardware)
            {
                hardware.Update();
                var sensorAdapters = hardware.Sensors.Select(s => new SensorAdapter(s)).ToList();

                if (hardware.HardwareType == HardwareType.Cpu) ReadCpu(hardware, sensorAdapters, metrics);

                if (hardware.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel)
                {
                    gpus.Add(new GpuSensors(hardware.HardwareType, sensorAdapters, hardware.Name));
                }

                if (hardware.HardwareType == HardwareType.Memory) ReadMemory(hardware, metrics);
                if (_enableStorageSensors && hardware.HardwareType == HardwareType.Storage) ReadStorage(hardware, metrics);
            }

            HardwareGpuReader.ApplyPrimary(metrics, gpus);
            FillRamFallback(metrics);
            return metrics;
        }

        private void ReadCpu(IHardware hardware, IReadOnlyList<IHardwareSensorData> adapters, HardwareMetrics metrics)
        {
            LogCpuTemperatureSensorsOnce(hardware);
            metrics.CpuName = hardware.Name;
            metrics.CpuLoad = FirstValue(hardware, SensorType.Load, "Total");
            metrics.CpuTemp = HardwareSensorReader.SelectCpuTemperature(adapters);
            metrics.CpuPower = FirstValue(hardware, SensorType.Power, "Package");
            metrics.CpuClock = FirstValue(hardware, SensorType.Clock, string.Empty);
            metrics.CoreTemps = hardware.Sensors.Where(IsCoreTemperature).Select(DescribeCoreTemperature).ToList();
        }

        private void LogCpuTemperatureSensorsOnce(IHardware hardware)
        {
            if (_cpuSensorsLogged) return;
            _cpuSensorsLogged = true;
            var sensors = hardware.Sensors.Where(s => s.SensorType == SensorType.Temperature).Select(DescribeDiscovered).ToList();
            _logger.Info($"CPU temperature sensors discovered [{hardware.Name}]: {(sensors.Count > 0 ? string.Join(", ", sensors) : "none")}");
        }

        private static string DescribeDiscovered(ISensor sensor) =>
            $"{sensor.Name} ({sensor.SensorType}): {(sensor.Value.HasValue ? $"{sensor.Value.Value:N1}°C" : "null")}";

        // "Distance to TjMax" is headroom, not a temperature.
        private static bool IsCoreTemperature(ISensor sensor) =>
            sensor.SensorType == SensorType.Temperature && sensor.Name.Contains("Core") && !sensor.Name.Contains("Distance");

        private static string DescribeCoreTemperature(ISensor sensor) =>
            $"{sensor.Name}: {(sensor.Value.HasValue ? $"{sensor.Value.Value:N1}°C" : "--")}";

        private static float FirstValue(IHardware hardware, SensorType type, string namePart) =>
            hardware.Sensors.FirstOrDefault(s => s.SensorType == type && s.Name.Contains(namePart))?.Value ?? 0;

        private static float NamedValue(IHardware hardware, SensorType type, string name) =>
            hardware.Sensors.FirstOrDefault(s => s.SensorType == type && s.Name == name)?.Value ?? 0;

        private static void ReadMemory(IHardware hardware, HardwareMetrics metrics)
        {
            metrics.RamUsagePct = NamedValue(hardware, SensorType.Load, "Memory");
            metrics.RamUsedGB = NamedValue(hardware, SensorType.Data, "Memory Used");
            metrics.RamAvailableGB = NamedValue(hardware, SensorType.Data, "Memory Available");
        }

        private static void ReadStorage(IHardware hardware, HardwareMetrics metrics)
        {
            var temperature = hardware.Sensors.FirstOrDefault(s => s.SensorType == SensorType.Temperature);
            if (temperature != null) metrics.StorageInfo = $"{hardware.Name}: {temperature.Value:N0}°C";
        }

        private static void FillRamFallback(HardwareMetrics metrics)
        {
            if (metrics.RamUsagePct != 0 && metrics.RamUsedGB != 0) return;

            if (!NativeMethods.TryGetPhysicalMemory(out ulong totalBytes, out ulong availableBytes)) return;

            const double BytesPerGigabyte = 1024d * 1024d * 1024d;
            double usedBytes = totalBytes - availableBytes;
            metrics.RamAvailableGB = Math.Round(availableBytes / BytesPerGigabyte, 1);
            metrics.RamUsedGB = Math.Round(usedBytes / BytesPerGigabyte, 1);
            metrics.RamUsagePct = Math.Round(usedBytes / totalBytes * 100, 1);
        }

        private void DisposeComputer()
        {
            try
            {
                _computer?.Close();
                _computer = null;
                _cpuSensorsLogged = false;
                _logger.Info("HardwareMonitorService sensors closed");
            }
            catch
            {
                // Ignore cleanup errors.
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            DisposeComputer();
        }
    }

    public class HardwareMetrics
    {
        public string CpuName { get; set; } = string.Empty;
        public string GpuName { get; set; } = string.Empty;
        public double CpuLoad { get; set; }
        public double? CpuTemp { get; set; }
        public double CpuPower { get; set; }
        public double CpuClock { get; set; }
        public List<string> CoreTemps { get; set; } = new List<string>();

        public double GpuLoad { get; set; }
        public double GpuTemp { get; set; }
        public double GpuHotSpot { get; set; }
        public double GpuVramTemp { get; set; }
        public double GpuCoreClock { get; set; }
        public double GpuMemClock { get; set; }
        public double GpuPower { get; set; }
        public double VramUsagePct { get; set; }
        public long? VramUsedBytes { get; set; }
        public long? VramTotalBytes { get; set; }

        public double RamUsagePct { get; set; }
        public double RamUsedGB { get; set; }
        public double RamAvailableGB { get; set; }
        public string StorageInfo { get; set; } = "No data";
    }
}
