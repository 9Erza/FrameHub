using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FrameHub.App.Controls;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>The cover grid creates tiles only for the rows in view.</summary>
[TestClass]
public sealed class LibraryCoverGridTests
{
    [TestMethod]
    public void TilePanel_RealizesOnlyRowsNearTheViewport() => Ui(() =>
    {
        var list = Grid(500, out VirtualizingTilePanel panel);

        // 4 columns, 2.3 rows in view plus one row of margin.
        Assert.IsTrue(panel.Children.Count is > 0 and <= 20, $"Realized {panel.Children.Count} of 500 tiles.");
        Assert.AreEqual(125 * 260d, panel.ExtentHeight);
        Assert.IsNotNull(list.ItemContainerGenerator.ContainerFromIndex(0));
        Assert.IsNull(list.ItemContainerGenerator.ContainerFromIndex(400));
    });

    [TestMethod]
    public void TilePanel_ScrollingRealizesTheNewRows_AndDropsTheOldOnes() => Ui(() =>
    {
        var list = Grid(500, out VirtualizingTilePanel panel);

        list.ScrollIntoView(list.Items[400]);
        list.UpdateLayout();

        Assert.IsNotNull(list.ItemContainerGenerator.ContainerFromIndex(400), "Keyboard navigation must reach any game.");
        Assert.IsNull(list.ItemContainerGenerator.ContainerFromIndex(0));
        Assert.IsTrue(panel.Children.Count <= 24, $"Realized {panel.Children.Count} tiles after scrolling.");
    });

    [TestMethod]
    public void TilePanel_FollowsRemovalAndRefill() => Ui(() =>
    {
        var list = Grid(40, out VirtualizingTilePanel panel);
        var items = (ObservableCollection<string>)list.ItemsSource;

        items.RemoveAt(1);
        list.UpdateLayout();
        Assert.AreEqual("game 2", ((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(1)).Content);

        items.Clear();
        list.UpdateLayout();
        Assert.AreEqual(0, panel.Children.Count);

        items.Add("new");
        list.UpdateLayout();
        Assert.AreEqual(1, panel.Children.Count);
    });

    private static System.Windows.Controls.ListBox Grid(int count, out VirtualizingTilePanel panel)
    {
        var factory = new FrameworkElementFactory(typeof(VirtualizingTilePanel));
        factory.SetValue(VirtualizingTilePanel.ItemWidthProperty, 100d);
        factory.SetValue(VirtualizingTilePanel.ItemHeightProperty, 260d);
        var list = new System.Windows.Controls.ListBox
        {
            ItemsSource = new ObservableCollection<string>(Enumerable.Range(0, count).Select(i => $"game {i}")),
            ItemsPanel = new ItemsPanelTemplate(factory),
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
        };
        ScrollViewer.SetCanContentScroll(list, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Hidden);
        // A code-built control takes its theme template only once it is initialized.
        list.BeginInit();
        list.EndInit();
        var size = new System.Windows.Size(410, 600);
        list.Measure(size);
        list.Arrange(new Rect(size));
        list.UpdateLayout();
        panel = Find(list) ?? throw new AssertFailedException("The list did not build its items panel.");
        return list;
    }

    private static VirtualizingTilePanel? Find(DependencyObject root)
    {
        if (root is VirtualizingTilePanel panel) return panel;
        return Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(root))
            .Select(i => Find(VisualTreeHelper.GetChild(root, i)))
            .FirstOrDefault(found => found is not null);
    }

    private static void Ui(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { test(); } catch (Exception ex) { failure = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)));
        if (failure is not null) Assert.Fail(failure.ToString());
    }
}
