using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.Core.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>
/// Shell navigation contract: everyday tasks, then tools, with Settings pinned under them; every
/// destination stays reachable in the collapsed rail and the project links live in About.
/// </summary>
[TestClass]
public sealed class ShellSidebarGroupTests
{
    [TestMethod]
    public void SidebarGroups_CoverAllNineKeysExactlyOnceInContractOrder()
    {
        using var shell = new ShellViewModel();
        var grouped = shell.SidebarPrimaryItems
            .Concat(shell.SidebarToolItems)
            .Concat(shell.SidebarSettingsItems)
            .Select(item => item.Key)
            .ToArray();
        CollectionAssert.AreEqual(
            new[] { "Dashboard", "Library", "Session", "Benchmarks", "Processes", "Profiles", "Hardware", "Logs", "Settings" },
            grouped);
        CollectionAssert.AreEquivalent(shell.NavigationItems.Select(item => item.Key).ToArray(), grouped);
    }

    [TestMethod]
    public void SidebarGroupTitles_AreLocalizedAndDistinct()
    {
        using var shell = new ShellViewModel();
        Assert.IsFalse(string.IsNullOrWhiteSpace(shell.SidebarPrimaryTitle));
        Assert.IsFalse(string.IsNullOrWhiteSpace(shell.SidebarToolsTitle));
        Assert.AreNotEqual(shell.SidebarPrimaryTitle, shell.SidebarToolsTitle);
        StringAssert.StartsWith(shell.AboutEntryText, shell.ProjectVersionLabel);
    }

    [TestMethod]
    public void CollapsedRail_AtMinimumWindow_KeepsEveryDestinationNamedAndSettingsAndAboutInView() => RunOnShell(window =>
    {
        var root = (FrameworkElement)window.Content;
        window.IsNarrowWindow = true;
        root.Measure(new Size(880, 460));
        root.Arrange(new Rect(0, 0, 880, 460));
        root.UpdateLayout();

        var items = Descendants(root).OfType<RadioButton>().ToArray();
        Assert.AreEqual(9, items.Length, "Every destination must stay in the collapsed rail.");
        Assert.IsTrue(items.All(item => !string.IsNullOrWhiteSpace(AutomationProperties.GetName(item))
            && item.ToolTip is string), "Icon-only items need a name and a tooltip.");

        var about = (Button)window.FindName("AboutButton");
        var settings = items.Single(item => item.CommandParameter as string == "Settings");
        foreach (FrameworkElement pinned in new FrameworkElement[] { settings, about })
        {
            Rect bounds = pinned.TransformToAncestor(root).TransformBounds(new Rect(pinned.RenderSize));
            Assert.IsTrue(pinned.ActualHeight > 0 && bounds.Bottom <= 460, $"{pinned.Name} is pushed out of view: {bounds}.");
            Assert.IsTrue(bounds.Right <= 64, $"{pinned.Name} does not fit the collapsed rail: {bounds}.");
        }
    });

    [TestMethod]
    public void AboutDialog_CarriesEveryProjectLink() => RunOnShell(window =>
    {
        var shell = (ShellViewModel)window.DataContext;
        AboutDialogContent content = window.BuildAboutContent("About");
        string[] captions = content.Links.Select(link => link.Text)
            .Append(content.Support.Text)
            .Append(content.Notices.Text)
            .Select(text => text ?? string.Empty)
            .ToArray();

        foreach (string expected in new[]
        {
            shell.SupportTooltip, shell.AuthorLabel, shell.WebsiteTooltip, shell.RepositoryTooltip, shell.StudioLabel,
            shell.Settings.OpenThirdPartyNoticesText
        })
        {
            CollectionAssert.Contains(captions, expected, "About must keep every project link.");
        }
    });

    private static void RunOnShell(Action<FrameHub.App.MainWindow> assert)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                if (Application.Current == null) new FrameHub.App.App().InitializeComponent();
                var window = new FrameHub.App.MainWindow();
                try
                {
                    assert(window);
                }
                finally
                {
                    ((IDisposable)window.DataContext).Dispose();
                }
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromMinutes(5)), "Shell test timed out.");
        if (failure is not null) Assert.Fail(failure.ToString());
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (DependencyObject descendant in Descendants(child)) yield return descendant;
        }
    }

    [TestMethod]
    public void Dashboard_NavigateSessionCommand_NavigatesToSessionWithoutMutation()
    {
        string settingsPath = Path.Combine(Path.GetTempPath(), $"fh-ledger-{Guid.NewGuid():N}.json");
        using var runtime = new AppRuntimeService(settingsPath);
        var localization = new LocalizationService(runtime.SettingsService);
        using var vm = new DashboardViewModel(localization, runtime);
        string? navigated = null;
        vm.NavigationRequested += key => navigated = key;

        Assert.IsFalse(string.IsNullOrWhiteSpace(vm.OpenLibraryText));
        Assert.IsFalse(string.IsNullOrWhiteSpace(vm.ConfigureSessionText));
        vm.NavigateSessionCommand.Execute(null);
        Assert.AreEqual("Session", navigated);
        Assert.IsFalse(vm.IsGamingModeActive);
    }

    [TestMethod]
    public void Library_ClearLibraryFilterCommand_ResetsSearchAndFilterOnly()
    {
        string settingsPath = Path.Combine(Path.GetTempPath(), $"fh-ledger-{Guid.NewGuid():N}.json");
        using var runtime = new AppRuntimeService(settingsPath);
        var localization = new LocalizationService(runtime.SettingsService);
        using var viewModel = new LibraryViewModel(localization, runtime);

        Assert.IsFalse(string.IsNullOrWhiteSpace(viewModel.ClearFilterText));
        viewModel.SearchText = "no-such-game-xyz";
        viewModel.SelectedFilterIndex = 1;
        viewModel.ClearLibraryFilterCommand.Execute(null);
        Assert.AreEqual(string.Empty, viewModel.SearchText);
        Assert.AreEqual(0, viewModel.SelectedFilterIndex);
    }
}
