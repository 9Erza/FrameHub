using FrameHub.App.Helpers;
using FrameHub.Core.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaFontFamily = System.Windows.Media.FontFamily;
using Button = System.Windows.Controls.Button;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;
using Control = System.Windows.Controls.Control;
using Application = System.Windows.Application;
using WpfWindow = System.Windows.Window;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace FrameHub.App.Services;

/// <summary>One button of the About dialog; an entry without a label or action is not shown.</summary>
public sealed record AboutDialogAction(string? Text, Action? Open);

public sealed record AboutDialogContent(
    string Title,
    string Message,
    AboutDialogAction Support,
    AboutDialogAction Notices,
    IReadOnlyList<AboutDialogAction> Links);

/// <summary><paramref name="Icon"/> names an icon resource; the dialog's own icon is used when null.</summary>
public sealed record ConfirmationDialogText(string Title, string Message, string Confirm, string Cancel, string? Icon = null);

public sealed record ConfirmationEntry(string Hint, Func<string, bool> UpdateAndValidate, string Placeholder = "");

/// <summary>
/// The one FrameHub dialog: a card with a title, a close cross, a message and the actions at the
/// bottom right. Red confirms a deletion, yellow an overwrite that can be undone, white a restore.
/// </summary>
public static class ModernDialogService
{
    private const double CardWidth = 440;

    public static void ShowInfo(WpfWindow? owner, string title, string message, string buttonText = "OK")
    {
        bool isWarning = message.StartsWith("[WARN]", StringComparison.OrdinalIgnoreCase);
        if (isWarning)
        {
            message = message[6..].TrimStart();
        }

        var dialog = CreateDialog(owner, title);
        var okButton = CreateButton(buttonText, "ContrastButton");
        okButton.IsDefault = true;
        okButton.Click += (_, _) => dialog.Close();

        var card = CreateCard(dialog, title, message, new CloseBehaviour(buttonText, ClosesOnEscape: true), isWarning);
        card.Children.Add(CreateButtonRow(okButton));
        Present(dialog, CreateFrame(card));
    }

    /// <summary>
    /// Modal destructive-action confirmation. Returns true only when the user
    /// explicitly clicks the confirm button; closing, Esc or Cancel returns false.
    /// </summary>
    public static bool ShowConfirm(WpfWindow? owner, string title, string message, string confirmText, string cancelText) =>
        PresentConfirmation(owner, new ConfirmationDialogText(title, message, confirmText, cancelText), new("DangerButton", "IconTrash"));

    public static bool ShowWarningConfirm(WpfWindow? owner, ConfirmationDialogText text) =>
        PresentConfirmation(owner, text, new("WarningButton", "IconRestore"));

    /// <summary>A restore that keeps the user's own data: neither a warning nor a deletion.</summary>
    public static bool ShowRestoreConfirm(WpfWindow? owner, ConfirmationDialogText text) =>
        PresentConfirmation(owner, text, new("ContrastButton", "IconRestore"));

    public static bool ShowTypedDelete(WpfWindow? owner, ConfirmationDialogText text, ConfirmationEntry entry) =>
        PresentConfirmation(owner, text, new("DangerButton", "IconTrash"), entry);

    private sealed record ConfirmationAppearance(string ButtonStyle, string Icon);

    private static bool PresentConfirmation(
        WpfWindow? owner, ConfirmationDialogText text, ConfirmationAppearance appearance, ConfirmationEntry? entry = null)
    {
        var dialog = CreateDialog(owner, text.Title);
        bool confirmed = false;

        var confirmButton = CreateButton(text.Confirm, appearance.ButtonStyle);
        if (Application.Current?.TryFindResource(text.Icon ?? appearance.Icon) is Geometry icon) ButtonIcon.SetData(confirmButton, icon);
        confirmButton.Click += (_, _) => { confirmed = true; dialog.Close(); };
        var cancelButton = CreateButton(text.Cancel, "SecondaryButton");
        cancelButton.IsCancel = true;
        cancelButton.Click += (_, _) => dialog.Close();
        cancelButton.IsDefault = true;
        dialog.Loaded += (_, _) => cancelButton.Focus();

        // Cancel alone answers Esc; the cross only repeats it for the pointer.
        var card = CreateCard(dialog, text.Title, text.Message, new CloseBehaviour(text.Cancel, ClosesOnEscape: false));
        if (entry is not null) card.Children.Add(CreateConfirmationEntry(entry, confirmButton));
        card.Children.Add(CreateButtonRow(cancelButton, confirmButton));

        Present(dialog, CreateFrame(card));
        return confirmed;
    }

    private static StackPanel CreateConfirmationEntry(ConfirmationEntry entry, Button confirmButton)
    {
        confirmButton.IsEnabled = false;
        var field = new TextBox { Margin = new Thickness(0, 6, 0, 0), MinHeight = 36, Tag = entry.Placeholder };
        field.SetResourceReference(FrameworkElement.StyleProperty, "HintTextBox");
        AutomationProperties.SetName(field, entry.Hint);
        field.TextChanged += (_, _) => confirmButton.IsEnabled = entry.UpdateAndValidate(field.Text);

        var panel = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        panel.Children.Add(new TextBlock
        {
            Text = entry.Hint,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ThemeBrush("BrushTextMuted", MediaBrushes.Gray)
        });
        panel.Children.Add(field);
        return panel;
    }

    /// <summary>
    /// About / Support dialog: product identity (version, author, MIT) plus
    /// explicit support and third-party-notices actions. No gating, no pop-ups,
    /// no feature promises.
    /// </summary>
    public static void ShowAbout(WpfWindow? owner, AboutDialogContent content)
    {
        var dialog = CreateDialog(owner, content.Title);
        var supportButton = CreateActionButton(dialog, content.Support, "SupportButton");
        var noticesButton = CreateActionButton(dialog, content.Notices, "SecondaryButton");

        var card = CreateCard(dialog, content.Title, content.Message, new CloseBehaviour(content.Title, ClosesOnEscape: true));

        // Identity links (author / website / repository) reuse the caller's external-link commands.
        var links = content.Links.Where(link => !string.IsNullOrWhiteSpace(link.Text) && link.Open is not null).ToList();
        if (links.Count > 0)
        {
            card.Children.Add(CreateLinkRow(dialog, links));
        }

        card.Children.Add(CreateButtonRow(noticesButton, supportButton));

        Present(dialog, CreateFrame(card));
    }

    private static MediaBrush ThemeBrush(string resourceKey, MediaBrush fallback)
        => (MediaBrush)(Application.Current?.TryFindResource(resourceKey) ?? fallback);

    private static WpfWindow CreateDialog(WpfWindow? owner, string title) => new()
    {
        Title = title,
        Owner = owner,
        WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner,
        SizeToContent = SizeToContent.WidthAndHeight,
        ResizeMode = ResizeMode.NoResize,
        WindowStyle = WindowStyle.None,
        AllowsTransparency = true,
        Background = MediaBrushes.Transparent,
        ShowInTaskbar = false,
        FontFamily = Application.Current?.TryFindResource("FrameHubFontFamily") as MediaFontFamily ?? new MediaFontFamily("Segoe UI"),
        SnapsToDevicePixels = true,
        UseLayoutRounding = true
    };

    /// <summary>Replaced by tests, which inspect a dialog instead of showing it.</summary>
    internal static Action<WpfWindow> ShowModal { get; set; } = static dialog => dialog.ShowDialog();

    private static void Present(WpfWindow dialog, Border frame)
    {
        dialog.Content = frame;
        ShowModal(dialog);
    }

    private static Border CreateFrame(StackPanel content) => new()
    {
        Width = CardWidth,
        Background = ThemeBrush("BrushSurface", MediaBrushes.Black),
        BorderBrush = ThemeBrush("BrushBorderDefault", MediaBrushes.Gray),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(12),
        Padding = new Thickness(20),
        Child = content
    };

    private sealed record CloseBehaviour(string Name, bool ClosesOnEscape);

    /// <summary>Title, close cross and message; the caller appends the actions.</summary>
    private static StackPanel CreateCard(WpfWindow dialog, string title, string message, CloseBehaviour close, bool isWarning = false)
    {
        var header = new DockPanel();
        var cross = CreateCloseButton(close);
        cross.Click += (_, _) => dialog.Close();
        DockPanel.SetDock(cross, Dock.Right);
        header.Children.Add(cross);
        header.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Foreground = ThemeBrush(isWarning ? "BrushWarning" : "BrushTextPrimary", MediaBrushes.White),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        });

        var card = new StackPanel();
        card.Children.Add(header);
        card.Children.Add(new TextBlock
        {
            Text = message,
            FontSize = 14,
            LineHeight = 20,
            Foreground = ThemeBrush("BrushTextSecondary", MediaBrushes.LightGray),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0)
        });
        return card;
    }

    private static Button CreateCloseButton(CloseBehaviour close)
    {
        var button = new Button { IsCancel = close.ClosesOnEscape, Width = 28, Height = 28, Padding = new Thickness(0), Margin = new Thickness(8, -4, -6, 0), VerticalAlignment = VerticalAlignment.Top };
        button.SetResourceReference(FrameworkElement.StyleProperty, "GhostButton");
        button.SetResourceReference(Control.ForegroundProperty, "BrushTextMuted");
        if (Application.Current?.TryFindResource("IconClose") is Geometry icon) ButtonIcon.SetData(button, icon);
        AutomationProperties.SetName(button, close.Name);
        return button;
    }

    private static Button CreateButton(string? text, string styleKey)
    {
        var button = new Button
        {
            Content = text,
            MinWidth = 66,
            MinHeight = 36,
            Padding = new Thickness(14, 0, 14, 0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        button.SetResourceReference(FrameworkElement.StyleProperty, styleKey);
        return button;
    }

    private static Button CreateActionButton(WpfWindow dialog, AboutDialogAction action, string styleKey)
    {
        var button = CreateButton(action.Text, styleKey);
        button.Click += (_, _) => RunAndClose(dialog, action.Open);
        return button;
    }

    private static void RunAndClose(WpfWindow dialog, Action? action)
    {
        try
        {
            action?.Invoke();
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Warn($"About dialog action failed: {ex.Message}");
        }

        dialog.Close();
    }

    private static StackPanel CreateButtonRow(params Button[] buttons)
    {
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0)
        };
        foreach (Button button in buttons)
        {
            button.Margin = new Thickness(row.Children.Count == 0 ? 0 : 8, 0, 0, 0);
            row.Children.Add(button);
        }

        return row;
    }

    private static WrapPanel CreateLinkRow(WpfWindow dialog, IEnumerable<AboutDialogAction> links)
    {
        var row = new WrapPanel { Margin = new Thickness(-10, 10, 0, 0) };
        foreach (AboutDialogAction link in links)
        {
            var button = new Button
            {
                Content = link.Text,
                MinWidth = 40,
                Height = 32,
                Padding = new Thickness(10, 0, 10, 0),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, "QuietButton");
            button.Click += (_, _) => RunAndClose(dialog, link.Open);
            row.Children.Add(button);
        }

        return row;
    }
}
