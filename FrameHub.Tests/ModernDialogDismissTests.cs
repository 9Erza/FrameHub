using System.Windows;
using System.Windows.Controls;
using FrameHub.App.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>Builds the dialogs without showing them.</summary>
[TestClass]
public sealed class ModernDialogDismissTests
{
    [TestMethod]
    public void EveryDialog_HasOneButtonThatEscActivates()
    {
        var cancelButtons = new List<string>();
        bool confirmed = true;
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            Action<Window> original = ModernDialogService.ShowModal;
            ModernDialogService.ShowModal = dialog => cancelButtons.Add(
                // The close cross has an icon instead of text.
                string.Join(",", Buttons(dialog).Where(button => button.IsCancel).Select(button => button.Content as string ?? "×")));
            try
            {
                ModernDialogService.ShowInfo(null, "Title", "Message");
                confirmed = ModernDialogService.ShowConfirm(null, "Title", "Message", "Delete", "Cancel");
                ModernDialogService.ShowAbout(null, new AboutDialogContent(
                    "Title", "Message", new("Support", () => { }), new("Notices", () => { }), []));
            }
            catch (Exception ex)
            {
                failure = ex;
            }
            finally
            {
                ModernDialogService.ShowModal = original;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.IsNull(failure, failure?.ToString());
        Assert.IsFalse(confirmed);
        CollectionAssert.AreEqual(new[] { "×", "Cancel", "×" }, cancelButtons);
    }

    private static IEnumerable<Button> Buttons(DependencyObject parent)
    {
        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            if (child is Button button) yield return button;
            foreach (Button nested in Buttons(child)) yield return nested;
        }
    }
}
