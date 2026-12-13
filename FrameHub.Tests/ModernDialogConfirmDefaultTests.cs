using System.Windows;
using System.Windows.Controls;
using FrameHub.App.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>Builds the confirmation without showing it.</summary>
[TestClass]
public sealed class ModernDialogConfirmDefaultTests
{
    [TestMethod]
    public void Confirmation_MakesCancelTheButtonForEnterAndEsc()
    {
        var buttons = new List<(string Text, bool IsDefault, bool IsCancel)>();
        bool confirmed = true;
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            Action<Window> original = ModernDialogService.ShowModal;
            ModernDialogService.ShowModal = dialog => buttons.AddRange(
                Buttons(dialog).Select(button => ((string)button.Content, button.IsDefault, button.IsCancel)));
            try
            {
                confirmed = ModernDialogService.ShowConfirm(null, "Title", "Message", "Exit anyway", "Cancel");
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
        CollectionAssert.AreEquivalent(new[] { ("Cancel", true, true), ("Exit anyway", false, false) }, buttons);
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
