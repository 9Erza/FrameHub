using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class ShellNavigationTests
{
    [TestMethod]
    public void Navigate_UpdatesCurrentKeyAndSelection()
    {
        using var shell = new ShellViewModel();
        Assert.AreEqual("Dashboard", shell.CurrentKey);

        shell.NavigateTo("Benchmarks");
        Assert.AreEqual("Benchmarks", shell.CurrentKey);
        Assert.IsTrue(shell.NavigationItems.Single(item => item.Key == "Benchmarks").IsSelected);
        Assert.IsFalse(shell.NavigationItems.Single(item => item.Key == "Dashboard").IsSelected);

        shell.NavigateTo("Settings");
        Assert.AreEqual("Settings", shell.CurrentKey);
    }

    [TestMethod]
    public void SupporterKeys_ExistInBothLanguages()
    {
        string[] required =
        [
            "Settings.Supporter.Title", "Settings.Supporter.Text", "Settings.Supporter.Action",
        ];
        foreach (string key in required)
        {
            Assert.IsTrue(LocalizationService.EnglishKeys.Contains(key), $"Missing English key {key}");
            Assert.IsTrue(LocalizationService.PolishKeys.Contains(key), $"Missing Polish key {key}");
            Assert.AreNotEqual(key, LocalizationService.Translate(key, "en"));
            Assert.AreNotEqual(key, LocalizationService.Translate(key, "pl"));
        }
    }
}
