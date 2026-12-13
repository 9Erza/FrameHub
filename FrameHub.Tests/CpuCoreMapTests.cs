using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.Core.Models;
using FrameHub.Core.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class CpuCoreMapTests
{
    /// <summary>Two performance cores with two threads each, then two efficiency cores.</summary>
    private static List<CoreInfo> HybridCores() => Enumerable.Range(0, 6).Select(index => new CoreInfo
    {
        Index = index,
        CoreIndex = index < 4 ? index / 2 : index - 2,
        IsThread = index < 4 && index % 2 == 1,
        IsECore = index >= 4,
    }).ToList();

    private string _directory = string.Empty;

    [TestInitialize]
    public void Setup() => _directory = Directory.CreateTempSubdirectory("fh-cpumap-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_directory, true);

    private LocalizationService Localization(string language)
    {
        var settings = new SettingsService(Path.Combine(_directory, "settings.json"));
        settings.SaveSettings(new AppSettings { Language = language });
        return new LocalizationService(settings);
    }

    [TestMethod]
    public void Map_GroupsThreadsByPhysicalCore_AndSeparatesEfficiencyCores()
    {
        var map = new CpuCoreMapViewModel(HybridCores(), Localization("en"));

        CollectionAssert.AreEqual(new[] { "P0", "P1" }, map.PerformanceCores.Select(core => core.Name).ToArray());
        CollectionAssert.AreEqual(new[] { 2, 3 }, map.PerformanceCores[1].Threads.Select(thread => thread.Index).ToArray());
        CollectionAssert.AreEqual(new[] { 4, 5 }, map.EfficiencyThreads.Select(thread => thread.Index).ToArray());
        Assert.AreEqual("Performance cores (P) · 2 cores, 4 threads", map.PerformanceTitle);
        Assert.AreEqual("Efficiency cores (E) · 2 threads", map.EfficiencyTitle);
    }

    [TestMethod]
    public void SelectingACore_SelectsItsThreads_AndTheCountFollows()
    {
        List<CoreInfo> cores = HybridCores();
        var map = new CpuCoreMapViewModel(cores, Localization("pl"));
        var changed = new List<string?>();
        map.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        cores[1].IsChecked = false;
        Assert.IsFalse(map.PerformanceCores[0].IsSelected, "A core with one thread off is not selected as a whole.");
        Assert.AreEqual("Wybrano 5 z 6 wątków", map.SelectionText);
        CollectionAssert.Contains(changed, nameof(map.SelectionText));

        map.PerformanceCores[0].IsSelected = true;
        Assert.IsTrue(cores[1].IsChecked);
        map.PerformanceCores[0].IsSelected = false;
        Assert.IsFalse(cores[0].IsChecked || cores[1].IsChecked);
        Assert.AreEqual("Wybrano 4 z 6 wątków", map.SelectionText);
    }
}
