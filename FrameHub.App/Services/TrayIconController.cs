using FrameHub.App.Helpers;
using FrameHub.App.ViewModels;
using FrameHub.Core.Models;
using FrameHub.Core.Services;
using System.Diagnostics;
using DrawingIcon = System.Drawing.Icon;
using DrawingSystemIcons = System.Drawing.SystemIcons;
using WinForms = System.Windows.Forms;

namespace FrameHub.App.Services;

/// <summary>Window operations the tray icon can request; the window stays their only owner.</summary>
internal sealed record TrayIconActions(
    Action Open,
    Action<string> OpenPage,
    Action Restart,
    Action Exit,
    Func<bool> ShouldStayVisible);

/// <summary>Sole owner of the notification-area icon, its context menu and balloon tips.</summary>
internal sealed class TrayIconController : IDisposable
{
    private static readonly System.Drawing.Color MenuBackground = System.Drawing.Color.FromArgb(15, 23, 42);
    private static readonly System.Drawing.Color MenuForeground = System.Drawing.Color.FromArgb(241, 245, 249);

    private readonly Func<ShellViewModel?> _viewModel;
    private readonly TrayIconActions _actions;
    private readonly List<(WinForms.ToolStripMenuItem Item, Func<ShellViewModel?, string> Text)> _localizedItems = new();
    private WinForms.NotifyIcon? _icon;

    public TrayIconController(Func<ShellViewModel?> viewModel, TrayIconActions actions)
    {
        _viewModel = viewModel;
        _actions = actions;
    }

    internal WinForms.ContextMenuStrip? Menu => _icon?.ContextMenuStrip;

    public void Initialize()
    {
        if (_icon != null) return;

        _icon = new WinForms.NotifyIcon
        {
            Icon = LoadApplicationIcon(),
            Text = "FrameHub",
            ContextMenuStrip = BuildMenu(),
            Visible = _actions.ShouldStayVisible()
        };

        _icon.MouseClick += (_, e) =>
        {
            if (e.Button == WinForms.MouseButtons.Left) _actions.Open();
        };
        _icon.DoubleClick += (_, _) => _actions.Open();
    }

    public void RefreshTexts()
    {
        ShellViewModel? viewModel = _viewModel();
        foreach (var (item, text) in _localizedItems)
        {
            item.Text = text(viewModel);
        }
    }

    public void ShowNotification(string message)
    {
        Initialize();
        if (_icon is null) return;
        _icon.Visible = true;
        _icon.ShowBalloonTip(2500, "FrameHub", message, WinForms.ToolTipIcon.Info);
    }

    public void Show()
    {
        if (_icon != null) _icon.Visible = true;
    }

    public void Hide()
    {
        if (_icon != null) _icon.Visible = false;
    }

    public void Dispose()
    {
        _icon?.Dispose();
        _icon = null;
        _localizedItems.Clear();
    }

    private static DrawingIcon LoadApplicationIcon()
    {
        try
        {
            return DrawingIcon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule?.FileName ?? string.Empty) ?? DrawingSystemIcons.Application;
        }
        catch
        {
            return DrawingSystemIcons.Application;
        }
    }

    private WinForms.ContextMenuStrip BuildMenu()
    {
        var menu = new WinForms.ContextMenuStrip
        {
            Renderer = new FrameHubDarkMenuRenderer(),
            ShowCheckMargin = false,
            ShowImageMargin = false,
            BackColor = MenuBackground,
            ForeColor = MenuForeground,
            Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular)
        };

        var header = Item(vm => $"FrameHub {vm?.AppVersion ?? new AppInfo().Version}", onClick: null);
        header.Enabled = false;
        header.Font = new System.Drawing.Font("Segoe UI", 8.5F, System.Drawing.FontStyle.Bold);

        menu.Items.Add(header);
        menu.Items.Add(Item(vm => vm?.TrayOpenText ?? "Open FrameHub", _actions.Open));
        menu.Items.Add(BuildGoToItem());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add(Item(vm => vm?.TrayRestartText ?? "Restart FrameHub", _actions.Restart));
        menu.Items.Add(Item(vm => vm?.TrayExitText ?? "Exit FrameHub", _actions.Exit));
        return menu;
    }

    private WinForms.ToolStripMenuItem BuildGoToItem()
    {
        var goTo = Item(vm => vm?.TrayGoToText ?? "Go to", onClick: null);
        goTo.DropDown.Renderer = new FrameHubDarkMenuRenderer();
        if (goTo.DropDown is WinForms.ToolStripDropDownMenu subMenu)
        {
            subMenu.ShowCheckMargin = false;
            subMenu.ShowImageMargin = false;
        }
        goTo.DropDown.BackColor = MenuBackground;
        goTo.DropDown.ForeColor = MenuForeground;
        goTo.DropDown.Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular);

        goTo.DropDownItems.AddRange(new WinForms.ToolStripItem[]
        {
            PageItem("Dashboard", vm => vm?.TrayDashboardText ?? "Dashboard"),
            PageItem("Library", vm => vm?.TrayGamesOptimizationText ?? "Games & Optimization"),
            PageItem("Benchmarks", vm => vm?.TrayBenchmarksText ?? "Benchmarks"),
            PageItem("Hardware", vm => vm?.TrayHardwareText ?? "Hardware Monitor"),
            PageItem("Settings", vm => vm?.TraySettingsText ?? "Settings")
        });
        return goTo;
    }

    private WinForms.ToolStripMenuItem PageItem(string page, Func<ShellViewModel?, string> text)
        => Item(text, () => _actions.OpenPage(page));

    private WinForms.ToolStripMenuItem Item(Func<ShellViewModel?, string> text, Action? onClick)
    {
        var item = new WinForms.ToolStripMenuItem(text(_viewModel()));
        if (onClick != null) item.Click += (_, _) => onClick();
        _localizedItems.Add((item, text));
        return item;
    }
}
