using FrameHub.Core.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using MediaBrush = System.Windows.Media.Brush;
using MediaBrushes = System.Windows.Media.Brushes;
using MediaColor = System.Windows.Media.Color;
using MediaFontFamily = System.Windows.Media.FontFamily;
using MediaSolidColorBrush = System.Windows.Media.SolidColorBrush;
using UIElement = System.Windows.UIElement;
using WpfApplication = System.Windows.Application;
using WpfBorder = System.Windows.Controls.Border;
using WpfButton = System.Windows.Controls.Button;
using WpfColumnDefinition = System.Windows.Controls.ColumnDefinition;
using WpfControl = System.Windows.Controls.Control;
using WpfCornerRadius = System.Windows.CornerRadius;
using WpfCursor = System.Windows.Input.Cursors;
using WpfDropShadowEffect = System.Windows.Media.Effects.DropShadowEffect;
using WpfFontWeights = System.Windows.FontWeights;
using WpfGrid = System.Windows.Controls.Grid;
using WpfGridLength = System.Windows.GridLength;
using WpfGridUnitType = System.Windows.GridUnitType;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfResizeMode = System.Windows.ResizeMode;
using WpfSizeToContent = System.Windows.SizeToContent;
using WpfStackPanel = System.Windows.Controls.StackPanel;
using WpfTextAlignment = System.Windows.TextAlignment;
using WpfTextBlock = System.Windows.Controls.TextBlock;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfTextWrapping = System.Windows.TextWrapping;
using WpfThickness = System.Windows.Thickness;
using WpfVerticalAlignment = System.Windows.VerticalAlignment;
using WpfWindow = System.Windows.Window;
using WpfWindowStartupLocation = System.Windows.WindowStartupLocation;
using WpfWindowStyle = System.Windows.WindowStyle;

namespace FrameHub.App.Services;

/// <summary>One button of the About dialog; an entry without a label or action is not shown.</summary>
public sealed record AboutDialogAction(string? Text, Action? Open);

public sealed record AboutDialogContent(
    string Title,
    string Message,
    AboutDialogAction Support,
    AboutDialogAction Notices,
    IReadOnlyList<AboutDialogAction> Links);

public sealed record ConfirmationDialogText(string Title, string Message, string Confirm, string Cancel);

public sealed record ConfirmationEntry(string Hint, Func<string, bool> UpdateAndValidate);

public static class ModernDialogService
{
    public static void ShowInfo(WpfWindow? owner, string title, string message, string buttonText = "OK")
    {
        bool isWarning = message.StartsWith("[WARN]", StringComparison.OrdinalIgnoreCase);
        if (isWarning)
        {
            message = message[6..].TrimStart();
        }

        var dialog = CreateDialog(owner, title);
        var okButton = CreateButton(buttonText, "PrimaryButton");
        okButton.Click += (_, _) => dialog.Close();

        var header = isWarning
            ? CreateHeader(title, message, new HeaderStyle("!", DangerBrush, DangerBrush))
            : CreateHeader(title, message, new HeaderStyle("✓", AccentBrush, SecondaryTextBrush));
        var headerGrid = CreateClosableHeader(dialog, header);
        headerGrid.Margin = new WpfThickness(0, 0, 0, 18);

        var rootStack = new WpfStackPanel();
        rootStack.Children.Add(headerGrid);
        rootStack.Children.Add(okButton);

        var frame = CreateFrame(rootStack);
        frame.Effect = new WpfDropShadowEffect
        {
            BlurRadius = 26,
            ShadowDepth = 0,
            Opacity = 0.45,
            Color = MediaColor.FromRgb(0, 0, 0)
        };
        Present(dialog, frame);
    }

    /// <summary>
    /// Modal destructive-action confirmation. Returns true only when the user
    /// explicitly clicks the confirm button; closing, Esc or Cancel returns false.
    /// </summary>
    public static bool ShowConfirm(WpfWindow? owner, string title, string message, string confirmText, string cancelText) =>
        PresentConfirmation(owner, new ConfirmationDialogText(title, message, confirmText, cancelText), new ConfirmationAppearance("DangerButton", DangerBrush));

    public static bool ShowWarningConfirm(WpfWindow? owner, ConfirmationDialogText text) =>
        PresentConfirmation(owner, text, new ConfirmationAppearance("WarningButton", WarningBrush));

    public static bool ShowTypedDelete(WpfWindow? owner, ConfirmationDialogText text, ConfirmationEntry entry) =>
        PresentConfirmation(owner, text, new ConfirmationAppearance("DangerButton", DangerBrush), entry);

    private sealed record ConfirmationAppearance(string ButtonStyle, MediaBrush Icon);

    private static bool PresentConfirmation(
        WpfWindow? owner, ConfirmationDialogText text, ConfirmationAppearance appearance, ConfirmationEntry? entry = null)
    {
        var dialog = CreateDialog(owner, text.Title);
        bool confirmed = false;

        var confirmButton = CreateButton(text.Confirm, appearance.ButtonStyle);
        confirmButton.Click += (_, _) => { confirmed = true; dialog.Close(); };
        var cancelButton = CreateButton(text.Cancel, "SecondaryButton");
        cancelButton.IsCancel = true;
        cancelButton.Click += (_, _) => dialog.Close();
        cancelButton.IsDefault = true;
        dialog.Loaded += (_, _) => cancelButton.Focus();

        var rootStack = new WpfStackPanel();
        rootStack.Children.Add(CreateHeader(text.Title, text.Message, new HeaderStyle("!", appearance.Icon, SecondaryTextBrush)));
        if (entry is not null) rootStack.Children.Add(CreateConfirmationEntry(entry, confirmButton));
        rootStack.Children.Add(CreateButtonRow(cancelButton, confirmButton));

        Present(dialog, CreateFrame(rootStack));
        return confirmed;
    }

    private static WpfStackPanel CreateConfirmationEntry(ConfirmationEntry entry, WpfButton confirmButton)
    {
        confirmButton.IsEnabled = false;
        var field = new WpfTextBox { Margin = new WpfThickness(0, 6, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(field, entry.Hint);
        field.TextChanged += (_, _) => confirmButton.IsEnabled = entry.UpdateAndValidate(field.Text);

        var panel = new WpfStackPanel { Margin = new WpfThickness(0, 0, 0, 16) };
        panel.Children.Add(new WpfTextBlock
        {
            Text = entry.Hint,
            TextWrapping = WpfTextWrapping.Wrap,
            Foreground = SecondaryTextBrush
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

        var rootStack = new WpfStackPanel();
        var header = CreateHeader(content.Title, content.Message, new HeaderStyle("F", AccentBrush, SecondaryTextBrush));
        rootStack.Children.Add(CreateClosableHeader(dialog, header));

        // Identity links (author / website / repository) reuse the caller's external-link commands.
        var links = content.Links.Where(link => !string.IsNullOrWhiteSpace(link.Text) && link.Open is not null).ToList();
        if (links.Count > 0)
        {
            rootStack.Children.Add(CreateLinkRow(dialog, links));
        }

        rootStack.Children.Add(CreateButtonRow(noticesButton, supportButton));

        Present(dialog, CreateFrame(rootStack));
    }

    private sealed record HeaderStyle(string Glyph, MediaBrush IconBrush, MediaBrush MessageBrush);

    private static MediaBrush PrimaryTextBrush => Brush("BrushTextPrimary", MediaBrushes.White);
    private static MediaBrush SecondaryTextBrush => Brush("BrushTextSecondary", MediaBrushes.LightSteelBlue);
    private static MediaBrush AccentBrush => Brush("BrushPrimary", MediaBrushes.DeepSkyBlue);
    private static MediaBrush WarningBrush => Brush("BrushWarning", MediaBrushes.DarkOrange);
    private static MediaBrush DangerBrush => Brush("BrushDanger", Solid(255, 85, 85));

    private static MediaSolidColorBrush Solid(byte red, byte green, byte blue) => new(MediaColor.FromRgb(red, green, blue));

    private static MediaBrush Brush(string resourceKey, MediaBrush fallback)
        => (MediaBrush)(WpfApplication.Current?.TryFindResource(resourceKey) ?? fallback);

    private static WpfWindow CreateDialog(WpfWindow? owner, string title) => new()
    {
        Title = title,
        Owner = owner,
        WindowStartupLocation = owner == null ? WpfWindowStartupLocation.CenterScreen : WpfWindowStartupLocation.CenterOwner,
        SizeToContent = WpfSizeToContent.WidthAndHeight,
        ResizeMode = WpfResizeMode.NoResize,
        WindowStyle = WpfWindowStyle.None,
        AllowsTransparency = true,
        Background = MediaBrushes.Transparent,
        ShowInTaskbar = false,
        FontFamily = WpfApplication.Current?.TryFindResource("FrameHubFontFamily") as MediaFontFamily ?? new MediaFontFamily("Segoe UI"),
        SnapsToDevicePixels = true,
        UseLayoutRounding = true
    };

    /// <summary>Replaced by tests, which inspect a dialog instead of showing it.</summary>
    internal static Action<WpfWindow> ShowModal { get; set; } = static dialog => dialog.ShowDialog();

    private static void Present(WpfWindow dialog, WpfBorder frame)
    {
        dialog.Content = frame;
        ShowModal(dialog);
    }

    private static WpfBorder CreateFrame(WpfStackPanel content) => new()
    {
        Background = Brush("BrushSurface", Solid(14, 25, 45)),
        BorderBrush = Brush("BrushBorder", Solid(45, 68, 112)),
        BorderThickness = new WpfThickness(1),
        CornerRadius = new WpfCornerRadius(8),
        Padding = new WpfThickness(24),
        Child = content
    };

    private static WpfButton CreateButton(string? text, string styleKey)
    {
        var button = new WpfButton
        {
            Content = text,
            MinWidth = 120,
            Height = 40,
            Padding = new WpfThickness(18, 0, 18, 0),
            HorizontalAlignment = WpfHorizontalAlignment.Right,
            Cursor = WpfCursor.Hand
        };
        button.SetResourceReference(WpfControl.StyleProperty, styleKey);
        return button;
    }

    private static WpfButton CreateActionButton(WpfWindow dialog, AboutDialogAction action, string styleKey)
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

    /// <summary>The header with a close button, which Esc also activates.</summary>
    private static WpfGrid CreateClosableHeader(WpfWindow dialog, UIElement header)
    {
        var closeButton = CreateCloseButton();
        closeButton.Click += (_, _) => dialog.Close();
        return CreateTwoColumnGrid(header, closeButton, stretchFirst: true);
    }

    private static WpfButton CreateCloseButton() => new()
    {
        IsCancel = true,
        Content = "×",
        Width = 34,
        Height = 30,
        Padding = new WpfThickness(0),
        HorizontalAlignment = WpfHorizontalAlignment.Right,
        VerticalAlignment = WpfVerticalAlignment.Top,
        Cursor = WpfCursor.Hand,
        Background = MediaBrushes.Transparent,
        BorderThickness = new WpfThickness(0),
        Foreground = SecondaryTextBrush,
        FontSize = 18,
        FontWeight = WpfFontWeights.SemiBold
    };

    /// <summary>The icon beside the title and message.</summary>
    private static WpfGrid CreateHeader(string title, string message, HeaderStyle style)
    {
        var icon = new WpfBorder
        {
            Width = 46,
            Height = 46,
            CornerRadius = new WpfCornerRadius(8),
            Background = style.IconBrush,
            Opacity = 0.95,
            Child = new WpfTextBlock
            {
                Text = style.Glyph,
                Foreground = MediaBrushes.White,
                FontSize = 25,
                FontWeight = WpfFontWeights.Bold,
                HorizontalAlignment = WpfHorizontalAlignment.Center,
                VerticalAlignment = WpfVerticalAlignment.Center,
                TextAlignment = WpfTextAlignment.Center
            }
        };

        var text = new WpfStackPanel { Margin = new WpfThickness(16, 0, 0, 0) };
        text.Children.Add(new WpfTextBlock
        {
            Text = title,
            FontSize = 22,
            FontWeight = WpfFontWeights.SemiBold,
            Foreground = PrimaryTextBrush,
            TextWrapping = WpfTextWrapping.Wrap
        });
        text.Children.Add(new WpfTextBlock
        {
            Text = message,
            FontSize = 13,
            LineHeight = 20,
            Foreground = style.MessageBrush,
            TextWrapping = WpfTextWrapping.Wrap,
            Margin = new WpfThickness(0, 10, 0, 0),
            MaxWidth = 560
        });

        return CreateTwoColumnGrid(icon, text, stretchFirst: false);
    }

    private static WpfGrid CreateTwoColumnGrid(UIElement first, UIElement second, bool stretchFirst)
    {
        var star = new WpfGridLength(1, WpfGridUnitType.Star);
        var grid = new WpfGrid();
        grid.ColumnDefinitions.Add(new WpfColumnDefinition { Width = stretchFirst ? star : WpfGridLength.Auto });
        grid.ColumnDefinitions.Add(new WpfColumnDefinition { Width = stretchFirst ? WpfGridLength.Auto : star });
        WpfGrid.SetColumn(second, 1);
        grid.Children.Add(first);
        grid.Children.Add(second);
        return grid;
    }

    private static WpfStackPanel CreateButtonRow(WpfButton secondary, WpfButton primary)
    {
        var row = new WpfStackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = WpfHorizontalAlignment.Right,
            Margin = new WpfThickness(0, 18, 0, 0)
        };
        secondary.Margin = new WpfThickness(0, 0, 10, 0);
        row.Children.Add(secondary);
        row.Children.Add(primary);
        return row;
    }

    private static WpfStackPanel CreateLinkRow(WpfWindow dialog, IEnumerable<AboutDialogAction> links)
    {
        var row = new WpfStackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            Margin = new WpfThickness(62, 10, 0, 0),
        };
        foreach (AboutDialogAction link in links)
        {
            var button = new WpfButton
            {
                Content = link.Text,
                MinWidth = 40,
                Height = 32,
                Padding = new WpfThickness(10, 0, 10, 0),
                Margin = new WpfThickness(0, 0, 8, 0),
                Cursor = WpfCursor.Hand,
            };
            button.SetResourceReference(WpfControl.StyleProperty, "QuietButton");
            button.Click += (_, _) => RunAndClose(dialog, link.Open);
            row.Children.Add(button);
        }

        return row;
    }
}
