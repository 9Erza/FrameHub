using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services.Library;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class ShellNavigationTests
{
    [TestMethod]
    public void LeavingProcesses_StopsItsAutoRefresh_WhicheverPageIsOpenedNext()
    {
        using var shell = new ShellViewModel();
        shell.NavigateTo("Processes");
        var processes = (ProcessesViewModel)shell.CurrentViewModel;
        Assert.IsTrue(processes.IsAutoRefreshRunning);

        foreach (string next in new[] { "Benchmarks", "Hardware", "Library", "Dashboard" })
        {
            shell.NavigateTo("Processes");
            shell.NavigateTo(next);
            Assert.IsFalse(processes.IsAutoRefreshRunning, $"Auto-refresh kept running after leaving for {next}.");
        }
    }

    [TestMethod]
    public void EnteringSession_ShowsAGameAddedAfterStartup()
    {
        var library = new LibraryService();
        List<LibraryItem> original = library.LoadItems();
        try
        {
            using var shell = new ShellViewModel();
            var added = new LibraryItem { Id = "added-after-startup", DisplayName = "Added later", ProcessName = "added-later" };
            library.SaveItems([.. original, added]);

            shell.NavigateTo("Session");

            var session = (SessionOptimizationViewModel)shell.CurrentViewModel;
            Assert.IsTrue(session.Games.Any(game => game.Id == added.Id));
        }
        finally
        {
            library.SaveItems(original);
        }
    }

    [TestMethod]
    public void SessionBarAndSessionPage_ShareOneSelectedGame()
    {
        var library = new LibraryService();
        List<LibraryItem> original = library.LoadItems();
        try
        {
            library.SaveItems(
            [
                new LibraryItem { Id = "first", DisplayName = "First", ProcessName = "first-game" },
                new LibraryItem { Id = "second", DisplayName = "Second", ProcessName = "second-game" },
            ]);
            using var shell = new ShellViewModel();
            shell.NavigateTo("Session");
            var session = (SessionOptimizationViewModel)shell.CurrentViewModel;

            shell.SessionBar.SelectedGame = shell.SessionBar.Games.Single(game => game.Id == "second");
            Assert.AreEqual("second", session.SelectedGame?.Id);

            session.SelectedGame = session.Games.Single(game => game.Id == "first");
            Assert.AreEqual("first", shell.SessionBar.SelectedGame?.Id);
        }
        finally
        {
            library.SaveItems(original);
        }
    }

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
    public void SupportKeys_ExistInBothLanguages()
    {
        string[] required =
        [
            "Settings.Support.Title", "Settings.Support.Text", "Settings.Support.Action",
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
