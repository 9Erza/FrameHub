using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Services;
using System.Windows.Threading;

namespace FrameHub.App.ViewModels;

public sealed record HardwareSensorDetail(string Label, string Value);

/// <summary>One core reading: a short core label, its temperature and the sensor's own name.</summary>
public sealed record HardwareCoreReading(string Label, string Value, string Sensor);

public sealed class HardwareViewModel : ViewModelBase, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly AppRuntimeService _runtime;
    private readonly Func<bool> _isElevatedProbe;
    private readonly SystemTimerResolutionReader _timerResolutionReader;
    private SystemTimerResolutionSnapshot? _timerResolutionSnapshot;
    private readonly DispatcherTimer _timer;
    private IHardwareMonitorLease? _hardwareLease;
    private bool _pageActive;
    private bool _disposed;
    private bool _pollInProgress;
    private CancellationTokenSource? _pollCancellation;
    private double? _cpuTemp;
    private double _cpuLoad;
    private double _gpuTemp;
    private double _gpuLoad;
    private double _ramUsage;
    private double _ramUsedGb;
    private double _ramTotalGb;
    private double _vramUsage;
    private string _storageInfo = string.Empty;
    private HardwareMetrics _details = new();

    public string Title => _localization.T("Hardware.Title");
    public string Subtitle => _localization.T("Hardware.Subtitle");
    public string TelemetryTitle => _localization.T("Hardware.Telemetry.Title");
    public string TelemetryDescription => _localization.T("Hardware.Telemetry.Description");
    public string CpuLabel => _localization.T("Hardware.Cpu");
    public string GpuLabel => _localization.T("Hardware.Gpu");
    public string CpuLoadLabel => _localization.T("Hardware.CpuLoad");
    public string GpuLoadLabel => _localization.T("Hardware.GpuLoad");
    public string RamLabel => _localization.T("Hardware.Ram");
    public string VramLabel => _localization.T("Hardware.Vram");
    public string StorageLabel => _localization.T("Hardware.Storage");
    public string TemperatureLabel => _localization.T("Hardware.Temperature");
    public string MonitorOffTitle => _localization.T("Hardware.Monitor.OffTitle");
    public string EnableMonitorText => _localization.T("Hardware.Monitor.Enable");
    public string CoreTemperatureLabel => _localization.T("Hardware.CoreTemperatures");

    public IReadOnlyList<HardwareSensorDetail> CpuDetails =>
    [
        new(_localization.T("Hardware.CpuClock"), FormatSensor(_details.CpuClock / 1000, "GHz", "N1")),
        new(_localization.T("Hardware.Power"), FormatSensor(_details.CpuPower, "W"))
    ];

    public IReadOnlyList<HardwareSensorDetail> GpuDetails =>
    [
        new(_localization.T("Hardware.GpuClock"), FormatSensor(_details.GpuCoreClock, "MHz")),
        new(_localization.T("Hardware.VramClock"), FormatSensor(_details.GpuMemClock, "MHz")),
        new(_localization.T("Hardware.Power"), FormatSensor(_details.GpuPower, "W")),
        new(_localization.T("Hardware.GpuHotSpot"), FormatSensor(_details.GpuHotSpot, "°C")),
        new(_localization.T("Hardware.VramTemperature"), FormatSensor(_details.GpuVramTemp, "°C"))
    ];

    public IReadOnlyList<HardwareCoreReading> CoreTemperatureRows => _details.CoreTemps.Count == 0
        ? [new(Missing, string.Empty, string.Empty)]
        : _details.CoreTemps.Select(ToCoreReading).ToArray();

    private const string Missing = "—";

    /// <summary>"E-Core #9: 48,0°C" reads as "E8 48 °C", numbered like the CPU core map.</summary>
    public static HardwareCoreReading ToCoreReading(string reading)
    {
        int split = reading.LastIndexOf(": ", StringComparison.Ordinal);
        string sensor = split < 0 ? reading : reading[..split];
        string value = split < 0 ? string.Empty : reading[(split + 2)..].Replace("°C", "", StringComparison.Ordinal);
        bool known = double.TryParse(value, out double temperature);
        return new(ShortCoreName(sensor), known ? $"{temperature:N0} °C" : Missing, sensor);
    }

    private static string ShortCoreName(string sensor)
    {
        var match = System.Text.RegularExpressions.Regex.Match(sensor, @"^(?:CPU )?(?:(?<kind>[PE])-)?Core #(?<number>\d+)$");
        // Aggregates such as "Core Max" keep their distinguishing word; the full name stays in the tooltip.
        if (!match.Success) return sensor.StartsWith("Core ", StringComparison.Ordinal) ? sensor[5..].Trim('(', ')') : sensor;
        string kind = match.Groups["kind"].Value;
        return (kind.Length == 0 ? "C" : kind) + (int.Parse(match.Groups["number"].Value, System.Globalization.CultureInfo.InvariantCulture) - 1);
    }

    private string FormatSensor(double value, string unit, string format = "N0") =>
        double.IsFinite(value) && value > 0
            ? value.ToString(format, _localization.UiCulture) + " " + unit : Missing;

    private string FigureValue(double? value) =>
        IsMonitorEnabled && value is > 0 ? value.Value.ToString("N0", _localization.UiCulture) : Missing;

    private string ShareText(double share) =>
        string.Format(_localization.UiCulture, _localization.T("Hardware.InUse"), FigureValue(share));

    private string TotalText(double? gigabytes) => string.Format(_localization.UiCulture, _localization.T("Hardware.OfTotal"),
        gigabytes is > 0 ? gigabytes.Value.ToString("N1", _localization.UiCulture) : Missing);

    private static double? Gigabytes(long? bytes) => bytes / (1024.0 * 1024.0 * 1024.0);

    public string CpuName => _details.CpuName;
    public string GpuName => _details.GpuName;
    public string CpuTempValue => FigureValue(CpuTemp);
    public double CpuTempBar => CpuTemp ?? 0;
    public string CpuLoadValue => IsMonitorEnabled ? CpuLoad.ToString("N0", _localization.UiCulture) : Missing;
    public string GpuTempValue => FigureValue(GpuTemp);
    public string GpuLoadValue => IsMonitorEnabled ? GpuLoad.ToString("N0", _localization.UiCulture) : Missing;
    public string RamUsedValue => IsMonitorEnabled && RamTotalGb > 0 ? RamUsedGb.ToString("N1", _localization.UiCulture) : Missing;
    public string RamTotalValueText => TotalText(RamTotalGb);
    public string RamShareText => ShareText(RamUsage);
    public string VramUsedValue => IsMonitorEnabled && Gigabytes(VramUsedBytes) is { } used && VramTotalBytes > 0
        ? used.ToString("N1", _localization.UiCulture) : Missing;
    public string VramTotalValueText => TotalText(Gigabytes(VramTotalBytes));
    public string VramShareText => ShareText(VramUsage);
    public string MissingValueNote => _localization.T("Hardware.MissingValueNote");

    public bool AreStorageSensorsOff => !_runtime.Settings.EnableStorageSensors;
    public string EnableStorageText => _localization.T("Hardware.StorageSensors.Enable");
    public string StorageSensorsShort => _localization.T(AreStorageSensorsOff ? "Hardware.StorageSensors.Off" : "Hardware.StorageSensors.On");
    public string ProfileWatcherShort => _localization.T(!_runtime.IsProfileWatcherActive ? "Hardware.ProfileWatcher.ShortInactive"
        : IsProfileWatcherWorking ? "Hardware.ProfileWatcher.ShortActive" : "Hardware.ProfileWatcher.ShortIdle");
    public string ProcessRefreshTitle => _localization.T("Hardware.ProcessRefresh");
    public string HardwareRefreshTitle => _localization.T("Hardware.SensorRefresh");
    public string ProcessRefreshText => Every(_runtime.Settings.ProcessListRefreshSeconds);
    public string HardwareRefreshText => Every(_runtime.Settings.HardwareRefreshSeconds);
    private string Every(int seconds) =>
        string.Format(_localization.UiCulture, _localization.T("Hardware.Every"), Math.Clamp(seconds, 1, 10));

    public string TimerResolutionShort => _timerResolutionSnapshot is { Success: true } snapshot
        ? string.Format(_localization.UiCulture, _localization.T("Hardware.TimerResolution.Short"), snapshot.CurrentMilliseconds,
            Math.Min(snapshot.MinimumMilliseconds, snapshot.MaximumMilliseconds), Math.Max(snapshot.MinimumMilliseconds, snapshot.MaximumMilliseconds))
        : Missing;

    public Action? StorageSettingsRequested { get; set; }
    public RelayCommand OpenStorageSettingsCommand { get; }

    private void RefreshSensorDetails()
    {
        OnPropertyChanged(nameof(CpuDetails));
        OnPropertyChanged(nameof(GpuDetails));
        OnPropertyChanged(nameof(CoreTemperatureRows));
        OnPropertyChanged(nameof(CpuName));
        OnPropertyChanged(nameof(GpuName));
        NotifyFigures();
    }

    private void NotifyFigures()
    {
        foreach (string name in FigureProperties) OnPropertyChanged(name);
    }

    private static readonly string[] FigureProperties =
    [
        nameof(CpuTempValue), nameof(CpuTempBar), nameof(CpuLoadValue), nameof(GpuTempValue), nameof(GpuLoadValue),
        nameof(RamUsedValue), nameof(RamTotalValueText), nameof(RamShareText),
        nameof(VramUsedValue), nameof(VramTotalValueText), nameof(VramShareText)
    ];

    public string CpuElevationHintText => _localization.T("Hardware.CpuElevationHint");
    public string BackendStatusText => IsMonitorEnabled ? _localization.T("Hardware.BackendActive") : _localization.T("Hardware.BackendInactive");
    public string BackgroundBehaviorTitle => _localization.T("Hardware.BackgroundBehavior.Title");
    public string ProfileWatcherTitle => _localization.T("Hardware.ProfileWatcher.Title");
    /// <summary>True only when the watcher runs and has at least one enabled profile to apply.</summary>
    public bool IsProfileWatcherWorking => _runtime.IsProfileWatcherActive && _runtime.Profiles.Any(p => p.IsEnabled);
    public string ProfileWatcherStatus => !_runtime.IsProfileWatcherActive
        ? _localization.T("Hardware.ProfileWatcher.StatusInactive")
        : IsProfileWatcherWorking ? _localization.T("Hardware.ProfileWatcher.StatusActive") : _localization.T("Hardware.ProfileWatcher.StatusIdle");
    public string StorageSensorsTitle => _localization.T("Hardware.StorageSensors.Title");
    public string StorageSensorsDescription => _localization.T("Hardware.StorageSensors.Description");
    public string RefreshModesTitle => _localization.T("Hardware.RefreshModes.Title");
    public string RefreshModesDescription => _localization.T("Hardware.RefreshModes.Description");
    public string TimerResolutionTitle => _localization.T("Hardware.TimerResolution.Title");
    public string TimerResolutionDescription => _localization.T("Hardware.TimerResolution.Description");
    public string TimerResolutionRefreshText => _localization.T("Hardware.TimerResolution.Refresh");
    public string TimerResolutionStatus => _timerResolutionSnapshot is null
        ? _localization.T("Hardware.TimerResolution.NotRead")
        : _timerResolutionSnapshot.Success
            ? string.Format(System.Globalization.CultureInfo.CurrentCulture,
                _localization.T("Hardware.TimerResolution.Values"),
                _timerResolutionSnapshot.CurrentMilliseconds,
                Math.Min(_timerResolutionSnapshot.MinimumMilliseconds, _timerResolutionSnapshot.MaximumMilliseconds),
                Math.Max(_timerResolutionSnapshot.MinimumMilliseconds, _timerResolutionSnapshot.MaximumMilliseconds))
            : string.Format(System.Globalization.CultureInfo.CurrentCulture,
                _localization.T("Hardware.TimerResolution.Unavailable"),
                _timerResolutionSnapshot.Error);
    public RelayCommand RefreshTimerResolutionCommand { get; }
    public RelayCommand EnableMonitorCommand { get; }

    public void RefreshTimerResolution()
    {
        if (_disposed) return;
        _timerResolutionSnapshot = _timerResolutionReader.Read();
        OnPropertyChanged(nameof(TimerResolutionStatus));
        OnPropertyChanged(nameof(TimerResolutionShort));
    }


    public bool IsProcessElevated { get; }

    /// <summary>
    /// Represents the persisted global <see cref="Core.Models.AppSettings.HardwareMonitorEnabled"/> choice.
    /// Toggling persists through the runtime settings path and reconciles the shared sensor backend.
    /// </summary>
    public bool IsMonitorEnabled
    {
        get => _runtime.Settings.HardwareMonitorEnabled;
        set
        {
            if (_runtime.Settings.HardwareMonitorEnabled == value) return;
            _runtime.SetHardwareMonitorEnabled(value);
            OnSettingsChanged();
        }
    }

    public string MonitorStatus => IsMonitorEnabled ? _localization.T("Hardware.Monitor.On") : _localization.T("Hardware.Monitor.Off");
    public string MonitorDescription => IsMonitorEnabled
        ? _localization.T("Hardware.Monitor.DescriptionOn")
        : _localization.T("Hardware.Monitor.DescriptionOff");

    public static string FormatCpuTemp(bool isMonitorEnabled, double? cpuTemp)
        => isMonitorEnabled && cpuTemp.HasValue && cpuTemp.Value > 0 ? $"{cpuTemp.Value:N1} °C" : "-- °C";

    public static string FormatLoadPercent(bool isMonitorEnabled, double load)
        => isMonitorEnabled ? $"{load:N0}%" : "--%";

    public static string FormatUsedTotalGb(bool isMonitorEnabled, double usedGb, double totalGb)
        => isMonitorEnabled && totalGb > 0 ? $"{usedGb:N1} / {totalGb:N1} GB" : "-- / -- GB";

    public static string FormatVramUsedTotalGb(bool isMonitorEnabled, long? usedBytes, long? totalBytes)
        => isMonitorEnabled && usedBytes.HasValue && totalBytes.HasValue && totalBytes.Value > 0
            ? $"{usedBytes.Value / (1024.0 * 1024.0 * 1024.0):N1} / {totalBytes.Value / (1024.0 * 1024.0 * 1024.0):N1} GB"
            : "-- / -- GB";

    public static bool ShouldShowCpuElevationHint(bool isMonitorEnabled, double? cpuTemp, bool isProcessElevated)
        => isMonitorEnabled && (!cpuTemp.HasValue || cpuTemp.Value <= 0) && !isProcessElevated;

    public string CpuTempText => FormatCpuTemp(IsMonitorEnabled, CpuTemp);
    public string CpuLoadText => FormatLoadPercent(IsMonitorEnabled, CpuLoad);
    public string GpuTempText => IsMonitorEnabled && GpuTemp > 0 ? $"{GpuTemp:N1} °C" : "-- °C";
    public string GpuLoadText => FormatLoadPercent(IsMonitorEnabled, GpuLoad);
    public string RamUsageText => FormatLoadPercent(IsMonitorEnabled, RamUsage);
    public static string FormatStorageInfo(bool isMonitorEnabled, string? storageInfo, string unavailableText)
    {
        if (!isMonitorEnabled) return "--";
        return string.IsNullOrWhiteSpace(storageInfo) || storageInfo.Trim().Equals("No data", StringComparison.OrdinalIgnoreCase)
            ? unavailableText
            : storageInfo;
    }

    public string StorageInfoText => FormatStorageInfo(IsMonitorEnabled, StorageInfo, _localization.T("Hardware.StorageUnavailable"));

    public string StorageInfo
    {
        get => _storageInfo;
        set
        {
            if (SetProperty(ref _storageInfo, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(StorageInfoText));
            }
        }
    }
    public string RamUsedTotalText => FormatUsedTotalGb(IsMonitorEnabled, RamUsedGb, RamTotalGb);
    public string VramUsageText => FormatLoadPercent(IsMonitorEnabled, VramUsage);
    public string VramUsedTotalText => FormatVramUsedTotalGb(IsMonitorEnabled, VramUsedBytes, VramTotalBytes);

    public bool IsCpuElevationHintVisible => ShouldShowCpuElevationHint(IsMonitorEnabled, CpuTemp, IsProcessElevated);

    public double? CpuTemp { get => _cpuTemp; set { if (SetProperty(ref _cpuTemp, value)) { OnPropertyChanged(nameof(CpuTempText)); OnPropertyChanged(nameof(IsCpuElevationHintVisible)); } } }
    public double CpuLoad { get => _cpuLoad; set { if (SetProperty(ref _cpuLoad, value)) OnPropertyChanged(nameof(CpuLoadText)); } }
    public double GpuTemp { get => _gpuTemp; set { if (SetProperty(ref _gpuTemp, value)) OnPropertyChanged(nameof(GpuTempText)); } }
    public double GpuLoad { get => _gpuLoad; set { if (SetProperty(ref _gpuLoad, value)) OnPropertyChanged(nameof(GpuLoadText)); } }
    public double RamUsage { get => _ramUsage; set { if (SetProperty(ref _ramUsage, value)) OnPropertyChanged(nameof(RamUsageText)); } }
    public double RamUsedGb { get => _ramUsedGb; set { if (SetProperty(ref _ramUsedGb, value)) OnPropertyChanged(nameof(RamUsedTotalText)); } }
    public double RamTotalGb { get => _ramTotalGb; set { if (SetProperty(ref _ramTotalGb, value)) OnPropertyChanged(nameof(RamUsedTotalText)); } }
    public double VramUsage { get => _vramUsage; set { if (SetProperty(ref _vramUsage, value)) OnPropertyChanged(nameof(VramUsageText)); } }
    public long? VramUsedBytes { get; private set; }
    public long? VramTotalBytes { get; private set; }

    private void SetVramBytes(long? usedBytes, long? totalBytes)
    {
        bool changed = VramUsedBytes != usedBytes || VramTotalBytes != totalBytes;
        VramUsedBytes = usedBytes;
        VramTotalBytes = totalBytes;
        if (changed) OnPropertyChanged(nameof(VramUsedTotalText));
    }

    public HardwareViewModel(LocalizationService localization, AppRuntimeService runtime, Func<bool>? isElevatedProbe = null, SystemTimerResolutionReader? timerResolutionReader = null)
    {
        _localization = localization;
        _runtime = runtime;
        _timerResolutionReader = timerResolutionReader ?? new SystemTimerResolutionReader();
        RefreshTimerResolutionCommand = new RelayCommand(_ => RefreshTimerResolution());
        EnableMonitorCommand = new RelayCommand(_ => IsMonitorEnabled = true);
        OpenStorageSettingsCommand = new RelayCommand(_ => StorageSettingsRequested?.Invoke());
        _isElevatedProbe = isElevatedProbe ?? runtime.SettingsService.IsRunAsAdmin;
        IsProcessElevated = _isElevatedProbe();
        _runtime.WatcherStateChanged += OnWatcherStateChanged;
        _runtime.RuntimeStateChanged += OnRuntimeStateChanged;
        _timer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(Math.Clamp(_runtime.Settings.HardwareRefreshSeconds, 1, 10))
        };
        _timer.Tick += async (_, _) => await UpdateMetricsAsync();
    }

    private void OnWatcherStateChanged(object? sender, EventArgs e)
    {
        OnPropertyChanged(nameof(ProfileWatcherStatus));
        OnPropertyChanged(nameof(ProfileWatcherShort));
    }

    private void OnRuntimeStateChanged(object? sender, EventArgs e) => OnSettingsChanged();

    private void OnSettingsChanged()
    {
        OnPropertyChanged(nameof(IsMonitorEnabled));
        OnPropertyChanged(nameof(MonitorStatus));
        OnPropertyChanged(nameof(MonitorDescription));
        OnPropertyChanged(nameof(BackendStatusText));
        OnPropertyChanged(nameof(IsCpuElevationHintVisible));
        OnPropertyChanged(nameof(CpuTempText));
        OnPropertyChanged(nameof(CpuLoadText));
        OnPropertyChanged(nameof(GpuTempText));
        OnPropertyChanged(nameof(GpuLoadText));
        OnPropertyChanged(nameof(RamUsageText));
        OnPropertyChanged(nameof(RamUsedTotalText));
        OnPropertyChanged(nameof(VramUsageText));
        OnPropertyChanged(nameof(VramUsedTotalText));
        OnPropertyChanged(nameof(StorageInfoText));
        if (!IsMonitorEnabled)
        {
            _details = new HardwareMetrics();
            RefreshSensorDetails();
        }
        SyncPollingWithState();
    }

    /// <summary>
    /// Registers the Hardware page as an active hardware consumer. Safe to call repeatedly;
    /// each activation holds exactly one lease until <see cref="Deactivate"/> or disposal.
    /// </summary>
    public void Activate()
    {
        if (_disposed) return;
        if (!_pageActive)
        {
            _pageActive = true;
            _hardwareLease ??= _runtime.AcquireHardwareLease();
        }
        SyncPollingWithState();
        RefreshTimerResolution();
        // Settings may have changed on another page since the last visit.
        OnPropertyChanged(string.Empty);
    }

    /// <summary>
    /// Releases the Hardware page consumer. Navigating away never changes the persisted setting.
    /// </summary>
    public void Deactivate()
    {
        if (!_pageActive) return;
        _pageActive = false;
        StopPolling();
        if (!_pollInProgress)
        {
            ReleaseLeaseIfCurrent(_hardwareLease);
        }
    }

    private bool ShouldPoll => _pageActive && IsMonitorEnabled;

    private void SyncPollingWithState()
    {
        if (ShouldPoll == _timer.IsEnabled) return;

        if (ShouldPoll)
        {
            _timer.Start();
            _ = UpdateMetricsAsync();
        }
        else
        {
            StopPolling();
        }
    }

    private void StopPolling()
    {
        _timer.Stop();
        try
        {
            _pollCancellation?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void ReleaseLeaseIfCurrent(IHardwareMonitorLease? lease)
    {
        if (lease != null && ReferenceEquals(_hardwareLease, lease))
        {
            _hardwareLease = null;
            lease.Dispose();
        }
    }

    private async Task UpdateMetricsAsync()
    {
        var lease = _hardwareLease;
        if (lease == null || _pollInProgress || _disposed) return;
        if (!ShouldPoll) return;

        _pollInProgress = true;
        CancellationToken cancellation = RotatePollCancellation();
        try
        {
            var metrics = await Task.Run(_runtime.GetHardwareMetrics, cancellation);
            if (IsStale(cancellation)) return;
            ApplyMetrics(metrics);
        }
        catch (Exception ex)
        {
            if (!cancellation.IsCancellationRequested) _runtime.AddActivity(string.Format(_localization.T("Hardware.Activity.UpdateFailed"), ex.Message), "Warn");
        }
        finally
        {
            _pollInProgress = false;
            if (!_pageActive)
            {
                ReleaseLeaseIfCurrent(lease);
            }
        }
    }

    private CancellationToken RotatePollCancellation()
    {
        CancellationTokenSource? previousPoll = _pollCancellation;
        _pollCancellation = new CancellationTokenSource();
        // Cancel first, then release: the in-flight poll captured the old token
        // (dispose-safe for polling), so rotation no longer abandons sources.
        previousPoll?.Cancel();
        previousPoll?.Dispose();
        return _pollCancellation.Token;
    }

    /// <summary>A finished poll must not be shown once it was cancelled or the page stopped polling.</summary>
    private bool IsStale(CancellationToken cancellation)
        => cancellation.IsCancellationRequested || _disposed || !ShouldPoll;

    private void ApplyMetrics(HardwareMetrics metrics)
    {
        CpuTemp = metrics.CpuTemp.HasValue ? Math.Round(metrics.CpuTemp.Value, 1) : null;
        CpuLoad = Math.Round(metrics.CpuLoad, 1);
        GpuTemp = Math.Round(metrics.GpuTemp, 1);
        GpuLoad = Math.Round(metrics.GpuLoad, 1);
        RamUsage = Math.Round(metrics.RamUsagePct, 1);
        RamUsedGb = Math.Round(metrics.RamUsedGB, 1);
        RamTotalGb = Math.Round(metrics.RamUsedGB + metrics.RamAvailableGB, 1);
        VramUsage = Math.Round(metrics.VramUsagePct, 1);
        SetVramBytes(metrics.VramUsedBytes, metrics.VramTotalBytes);
        StorageInfo = metrics.StorageInfo ?? string.Empty;
        _details = metrics;
        RefreshSensorDetails();
    }

    public void RefreshTexts() => OnPropertyChanged(string.Empty);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _runtime.WatcherStateChanged -= OnWatcherStateChanged;
        _runtime.RuntimeStateChanged -= OnRuntimeStateChanged;
        _pageActive = false;
        StopPolling();
        _hardwareLease?.Dispose();
        _hardwareLease = null;
        _pollCancellation?.Dispose();
        _pollCancellation = null;
    }
}
