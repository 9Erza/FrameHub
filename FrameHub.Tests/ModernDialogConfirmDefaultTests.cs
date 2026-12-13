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
                // The close cross has an icon instead of text; it must stay neither default nor cancel.
                Buttons(dialog).Select(button => (button.Content as string ?? "close", button.IsDefault, button.IsCancel)));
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
        CollectionAssert.AreEquivalent(new[] { ("close", false, false), ("Cancel", true, true), ("Exit anyway", false, false) }, buttons);
    }

    [TestMethod]
    public void TypedDelete_OnlyEnablesConfirmationForTheRequiredText()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            Action<Window> original = ModernDialogService.ShowModal;
            try
            {
                ModernDialogService.ShowModal = dialog =>
                {
                    Button delete = Buttons(dialog).Single(button => Equals(button.Content, "Delete"));
                    TextBox field = FindEntry(dialog);
                    Assert.IsFalse(delete.IsEnabled);
                    field.Text = "reset";
                    Assert.IsFalse(delete.IsEnabled);
                    field.Text = "RESET";
                    Assert.IsTrue(delete.IsEnabled);
                    field.Text = string.Empty;
                    Assert.IsFalse(delete.IsEnabled);
                };
                Assert.IsFalse(ModernDialogService.ShowTypedDelete(
                    null, new ConfirmationDialogText("Title", "Message", "Delete", "Cancel"),
                    new ConfirmationEntry("Type RESET", value => value == "RESET")));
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
    }

    private static TextBox FindEntry(Window dialog) => Descendants(dialog).OfType<TextBox>().Single();

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        foreach (DependencyObject child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
        {
            yield return child;
            foreach (DependencyObject nested in Descendants(child)) yield return nested;
        }
    }

    private static IEnumerable<Button> Buttons(DependencyObject parent) =>
        Descendants(parent).OfType<Button>();
}
