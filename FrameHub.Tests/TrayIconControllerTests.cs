using System.Linq;
using FrameHub.App.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WinForms = System.Windows.Forms;

namespace FrameHub.Tests;

[TestClass]
public sealed class TrayIconControllerTests
{
    [TestMethod]
    public void Menu_RoutesEveryEntryToItsWindowAction()
    {
        var calls = new List<string>();
        // The icon is created hidden so that the test never shows anything on the desktop.
        using var controller = new TrayIconController(() => null, new TrayIconActions(
            Open: () => calls.Add("open"),
            OpenPage: page => calls.Add(page),
            Restart: () => calls.Add("restart"),
            Exit: () => calls.Add("exit"),
            ShouldStayVisible: () => false));

        controller.Initialize();

        var items = controller.Menu!.Items.OfType<WinForms.ToolStripMenuItem>().ToList();
        CollectionAssert.AreEqual(
            new[] { "Open FrameHub", "Go to", "Restart FrameHub", "Exit FrameHub" },
            items.Skip(1).Select(item => item.Text).ToArray());
        Assert.IsFalse(items[0].Enabled, "The version header is informational.");

        var pages = items[2].DropDownItems.OfType<WinForms.ToolStripMenuItem>().ToList();
        items[1].PerformClick();
        pages.ForEach(page => page.PerformClick());
        items[3].PerformClick();
        items[4].PerformClick();

        CollectionAssert.AreEqual(
            new[] { "open", "Dashboard", "Library", "Benchmarks", "Hardware", "Settings", "restart", "exit" },
            calls);
    }
}
