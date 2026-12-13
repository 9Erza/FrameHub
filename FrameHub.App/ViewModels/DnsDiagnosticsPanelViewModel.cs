using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Services.Network;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace FrameHub.App.ViewModels;

/// <summary>
/// Read-only DNS diagnostics panel (dyrektywa §6.1). Presentation-only adapter
/// over the existing <see cref="DnsDiagnosticsService"/>: shows adapters, current
/// resolvers and preset latency comparison. It NEVER mutates Windows network
/// settings — there is no Apply/Rollback/DHCP code path here by design.
/// </summary>
public sealed class DnsDiagnosticsPanelViewModel : ViewModelBase, IDisposable
{
    private readonly LocalizationService _localization;
    private readonly DnsDiagnosticsService _service = new();
    private readonly SynchronizationContext? _uiSyncContext;
    private string _hostname = "example.com";
    private string _customResolver = string.Empty;
    private bool _isComparing;
    private string _statusText = string.Empty;
    private CancellationTokenSource? _compareCts;

    public sealed record AdapterRow(string Name, string Status, string Addresses, string DnsServers, string Source);
    /// <summary>A public resolver and whether the next comparison includes it.</summary>
    public sealed record PresetRow(string Id, string DisplayName, string Servers, string? DohTemplate)
    {
        public bool IsSelected { get; set; } = true;
    }

    public sealed record CompareRow(string Resolver, string Address, string Latency, bool Success, string Verdict);

    public string DetailsText => _localization.T("Dns.Details");
    public string Title => _localization.T("Dns.Title");
    public string Description => _localization.T("Dns.Description");
    public string ReadOnlyNotice => _localization.T("Dns.ReadOnlyNotice");
    public string AdaptersTitle => _localization.T("Dns.AdaptersTitle");
    public string NoAdaptersText => _localization.T("Dns.NoAdapters");
    public string PresetsTitle => _localization.T("Dns.PresetsTitle");
    public string CompareTitle => _localization.T("Dns.CompareTitle");
    public string HostnameLabel => _localization.T("Dns.Hostname");
    public string CustomResolverLabel => _localization.T("Dns.CustomResolver");
    public string CompareButtonText => _localization.T("Dns.Compare");
    public string CancelButtonText => _localization.T("Dns.CancelCompare");
    public string RefreshAdaptersText => _localization.T("Dns.RefreshAdapters");
    public string ActiveSummary { get; private set; } = string.Empty;
    public string StatusText => _statusText;
    public bool IsComparing => _isComparing;
    public bool IsCompareIdle => !_isComparing;

    public ObservableCollection<AdapterRow> Adapters { get; } = new();
    public ObservableCollection<PresetRow> Presets { get; } = new();
    public ObservableCollection<CompareRow> Results { get; } = new();

    public string Hostname
    {
        get => _hostname;
        set => SetProperty(ref _hostname, value ?? string.Empty);
    }

    public string CustomResolver
    {
        get => _customResolver;
        set => SetProperty(ref _customResolver, value ?? string.Empty);
    }

    public ICommand RefreshAdaptersCommand { get; }
    public ICommand CompareCommand { get; }
    public ICommand CancelCompareCommand { get; }

    public DnsDiagnosticsPanelViewModel(LocalizationService localization)
    {
        _localization = localization;
        // Captured on the UI thread (composition root creates VMs on the UI thread):
        // CompareAsync awaits with ConfigureAwait(false) and must marshal bound
        // collection/property updates back here. Null in tests/headless hosts means
        // "already on the right thread": update inline instead of Invoke, which
        // would hang forever on a dispatcher without a message loop.
        _uiSyncContext = SynchronizationContext.Current;
        RefreshAdaptersCommand = new RelayCommand(_ => LoadAdapters());
        CompareCommand = new RelayCommand(_ => _ = CompareAsync(), _ => !IsComparing);
        CancelCompareCommand = new RelayCommand(_ => _compareCts?.Cancel(), _ => IsComparing);
        LoadAdapters();
        LoadPresets();
        _statusText = _localization.T("Dns.StatusIdle");
    }

    public void LoadAdapters()
    {
        Adapters.Clear();
        IReadOnlyList<DnsDiagnosticsService.AdapterDnsInfo> infos;
        try
        {
            infos = _service.GetAdapters();
        }
        catch (Exception ex)
        {
            ActiveSummary = _localization.T("Dns.NoActive");
            OnPropertyChanged(nameof(ActiveSummary));
            _statusText = string.Format(_localization.T("Dns.AdaptersFailed"), ex.Message);
            OnPropertyChanged(nameof(StatusText));
            return;
        }

        foreach (var info in infos.OrderByDescending(a => a.IsUp).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
        {
            string addresses = info.Ipv4Addresses.Concat(info.Ipv6Addresses).DefaultIfEmpty("—").Aggregate((a, b) => a + ", " + b);
            string servers = info.DnsServers.Length == 0
                ? _localization.T("Dns.NoResolver")
                : string.Join(", ", info.DnsServers);
            string source = info.DnsFromDhcp ? _localization.T("Dns.SourceDhcp") : _localization.T("Dns.SourceStatic");
            Adapters.Add(new AdapterRow(info.Name, info.IsUp ? _localization.T("Dns.Up") : _localization.T("Dns.OtherStatus"), addresses, servers, source));
        }

        var active = infos.Where(a => a.IsUp && a.DnsServers.Length > 0 &&
            a.Ipv4Addresses.Concat(a.Ipv6Addresses).Any(address =>
                System.Net.IPAddress.TryParse(address, out var ip) && !System.Net.IPAddress.IsLoopback(ip))).ToList();
        ActiveSummary = active.Count == 0
            ? _localization.T("Dns.NoActive")
            : string.Format(_localization.T("Dns.ActiveSummary"), active.Count, string.Join(", ", active.SelectMany(a => a.DnsServers).Distinct()));
        OnPropertyChanged(nameof(ActiveSummary));
        _statusText = _localization.T("Dns.StatusIdle");
        OnPropertyChanged(nameof(StatusText));
    }

    public void RefreshTexts()
    {
        LoadPresets();
        OnPropertyChanged(nameof(DetailsText));
        OnPropertyChanged(nameof(ColumnServerText));
        OnPropertyChanged(nameof(ColumnAddressText));
        OnPropertyChanged(nameof(ColumnLatencyText));
        OnPropertyChanged(nameof(ColumnResultText));
        OnPropertyChanged(nameof(LatencyNoteText));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(ReadOnlyNotice));
        OnPropertyChanged(nameof(AdaptersTitle));
        OnPropertyChanged(nameof(NoAdaptersText));
        OnPropertyChanged(nameof(PresetsTitle));
        OnPropertyChanged(nameof(CompareTitle));
        OnPropertyChanged(nameof(HostnameLabel));
        OnPropertyChanged(nameof(CustomResolverLabel));
        OnPropertyChanged(nameof(CompareButtonText));
        OnPropertyChanged(nameof(CancelButtonText));
        OnPropertyChanged(nameof(RefreshAdaptersText));
        OnPropertyChanged(nameof(StatusText));
        LoadAdapters();
    }

    private void LoadPresets()
    {
        var excluded = Presets.Where(p => !p.IsSelected).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        Presets.Clear();
        foreach (var preset in DnsDiagnosticsService.Presets)
        {
            string servers = string.Join(", ", preset.Ipv4Servers.Concat(preset.Ipv6Servers));
            Presets.Add(new PresetRow(preset.Id, preset.DisplayName, servers, preset.DohTemplate) { IsSelected = !excluded.Contains(preset.Id) });
        }
    }

    private async Task CompareAsync()
    {
        if (IsComparing) return;
        // Cancel-then-dispose rotation (QA P2-2): the superseded run captured a
        // CancellationToken struct that stays usable after Dispose; only reads of
        // the source's .Token property would throw, and none happen after an await.
        CancellationTokenSource? previous = _compareCts;
        _compareCts = new CancellationTokenSource();
        previous?.Cancel();
        previous?.Dispose();
        CancellationToken token = _compareCts.Token;

        string hostname = Hostname.Trim();
        if (string.IsNullOrWhiteSpace(hostname))
        {
            _statusText = _localization.T("Dns.HostnameRequired");
            OnPropertyChanged(nameof(StatusText));
            DisposeCompareCts();
            return;
        }

        var targets = new List<(string Label, string Ip)>();
        string custom = CustomResolver.Trim();
        if (!string.IsNullOrWhiteSpace(custom) && !System.Net.IPAddress.TryParse(custom, out _))
        {
            _statusText = _localization.T("Dns.CustomInvalid");
            OnPropertyChanged(nameof(StatusText));
            DisposeCompareCts();
            return;
        }

        var selected = DnsDiagnosticsService.Presets.Where(preset => Presets.Any(row => row.Id == preset.Id && row.IsSelected));
        targets.AddRange(BuildCompareTargets(selected, custom, _localization.T("Dns.CustomLabel")));
        if (targets.Count == 0)
        {
            _statusText = _localization.T("Dns.NoTargets");
            OnPropertyChanged(nameof(StatusText));
            DisposeCompareCts();
            return;
        }

        SetComparing(true);
        PostToUi(() => Results.Clear());
        _statusText = string.Format(_localization.T("Dns.Comparing"), hostname);
        OnPropertyChanged(nameof(StatusText));

        var timeout = TimeSpan.FromSeconds(3);
        foreach (var (label, ip) in targets)
        {
            if (token.IsCancellationRequested) break;
            DnsDiagnosticsService.ResolverLatencyResult result;
            try
            {
                result = await _service.MeasureResolverLatencyAsync(hostname, ip, timeout, cancellationToken: token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                result = new DnsDiagnosticsService.ResolverLatencyResult(ip, hostname, false, 0, ex.Message);
            }

            var row = DescribeProbe(label, ip, result);
            PostToUi(() => Results.Add(row));
        }

        _statusText = token.IsCancellationRequested
            ? _localization.T("Dns.Cancelled")
            : string.Format(_localization.T("Dns.CompareDone"), Results.Count(r => r.Success), Results.Count);
        PostToUi(() => OnPropertyChanged(nameof(StatusText)));
        PostToUi(() => SetComparing(false));
    }

    private CompareRow DescribeProbe(string label, string ip, DnsDiagnosticsService.ResolverLatencyResult result)
    {
        if (!result.Success) return new CompareRow(label, ip, "—", false, result.Error ?? _localization.T("Dns.ProbeFailed"));
        string latency = string.Format(System.Globalization.CultureInfo.CurrentCulture, _localization.T("Dns.LatencyValue"), result.LatencyMs);
        return new CompareRow(label, ip, latency, true, _localization.T("Dns.ResultOk"));
    }

    public string ColumnServerText => _localization.T("Dns.ColumnServer");
    public string ColumnAddressText => _localization.T("Dns.ColumnAddress");
    public string ColumnLatencyText => _localization.T("Dns.ColumnLatency");
    public string ColumnResultText => _localization.T("Dns.ColumnResult");
    public string LatencyNoteText => _localization.T("Dns.LatencyNote");

    /// <summary>
    /// Builds the latency-compare target list: first IPv4 + first IPv6 server of
    /// every preset (QA R1 P3: both families, family-labelled), plus the custom
    /// resolver when set (already validated by the caller). Pure and unit-tested.
    /// </summary>
    internal static IReadOnlyList<(string Label, string Ip)> BuildCompareTargets(
        IEnumerable<DnsDiagnosticsService.DnsPreset> presets,
        string customResolver,
        string customLabel)
    {
        var targets = new List<(string Label, string Ip)>();
        foreach (var preset in presets)
        {
            if (preset.Ipv4Servers.Length > 0)
            {
                targets.Add(($"{preset.DisplayName} (IPv4)", preset.Ipv4Servers[0]));
            }
            if (preset.Ipv6Servers.Length > 0)
            {
                targets.Add(($"{preset.DisplayName} (IPv6)", preset.Ipv6Servers[0]));
            }
        }

        if (!string.IsNullOrWhiteSpace(customResolver))
        {
            targets.Add((customLabel, customResolver));
        }

        return targets;
    }

    private void PostToUi(Action action)
    {
        var ui = _uiSyncContext;
        if (ui == null || ReferenceEquals(SynchronizationContext.Current, ui))
        {
            action();
            return;
        }

        ui.Send(_ => action(), null);
    }

    private void SetComparing(bool comparing)
    {
        if (!SetProperty(ref _isComparing, comparing)) return;
        OnPropertyChanged(nameof(IsComparing));
        OnPropertyChanged(nameof(IsCompareIdle));
    }

    private void DisposeCompareCts()
    {
        CancellationTokenSource? current = _compareCts;
        _compareCts = null;
        current?.Cancel();
        current?.Dispose();
    }

    public void Dispose()
    {
        DisposeCompareCts();
    }
}
