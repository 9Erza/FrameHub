using System.ComponentModel;
using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Models;

namespace FrameHub.App.ViewModels;

/// <summary>One physical performance core: its logical processors, selectable together or one by one.</summary>
public sealed class CpuCoreGroup : ViewModelBase
{
    public CpuCoreGroup(int number, IReadOnlyList<CoreInfo> threads)
    {
        Name = "P" + number;
        Threads = threads;
        foreach (CoreInfo thread in threads) PropertyChangedEventManager.AddHandler(thread, OnThreadChanged, nameof(CoreInfo.IsChecked));
    }

    public string Name { get; }
    public IReadOnlyList<CoreInfo> Threads { get; }

    /// <summary>True only when every thread is selected; setting it selects or clears the whole core.</summary>
    public bool IsSelected
    {
        get => Threads.All(thread => thread.IsChecked);
        set
        {
            foreach (CoreInfo thread in Threads) thread.IsChecked = value;
        }
    }

    private void OnThreadChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(IsSelected));
}

/// <summary>
/// The CPU selection drawn as the chip is built: performance cores with their threads, then efficiency
/// cores. It only presents the CoreInfo flags its owner already holds.
/// </summary>
public sealed class CpuCoreMapViewModel : ViewModelBase
{
    private readonly LocalizationService _localization;
    private readonly IReadOnlyList<CoreInfo> _cores;

    public CpuCoreMapViewModel(IEnumerable<CoreInfo> cores, LocalizationService localization)
    {
        _localization = localization;
        _cores = cores.OrderBy(core => core.Index).ToList();
        PerformanceCores = _cores.Where(core => !core.IsECore)
            .GroupBy(core => (core.Group, core.CoreIndex))
            .Select((group, number) => new CpuCoreGroup(number, group.ToList()))
            .ToList();
        EfficiencyThreads = _cores.Where(core => core.IsECore).ToList();
        foreach (CoreInfo core in _cores) PropertyChangedEventManager.AddHandler(core, OnCoreChanged, nameof(CoreInfo.IsChecked));
    }

    public IReadOnlyList<CpuCoreGroup> PerformanceCores { get; }
    public IReadOnlyList<CoreInfo> EfficiencyThreads { get; }
    public bool HasEfficiencyCores => EfficiencyThreads.Count > 0;

    public string PerformanceTitle => string.Join(" · ",
        T(HasEfficiencyCores ? "CpuMap.PerformanceTitle" : "CpuMap.CoresTitle"),
        Counted("CpuMap.Cores.", PerformanceCores.Count) + ", " + Counted("CpuMap.Threads.", PerformanceCores.Sum(core => core.Threads.Count)));

    public string EfficiencyTitle => string.Join(" · ", T("CpuMap.EfficiencyTitle"), Counted("CpuMap.Threads.", EfficiencyThreads.Count));

    public string SelectionText => string.Format(_localization.UiCulture, T("CpuMap.Selected"), _cores.Count(core => core.IsChecked), _cores.Count);

    public string AllText => T("CpuMap.All");
    public string ClearText => T("CpuMap.Clear");
    public string NoSmtText => T("CpuMap.NoSmt");
    public string NoECoresText => T("CpuMap.NoECores");

    public void RefreshTexts() => OnPropertyChanged(string.Empty);

    private void OnCoreChanged(object? sender, PropertyChangedEventArgs e) => OnPropertyChanged(nameof(SelectionText));

    private string T(string key) => _localization.T(key);

    private string Counted(string keyPrefix, int count) =>
        string.Format(_localization.UiCulture, T(keyPrefix + PluralForm.Of(count)), count);
}
