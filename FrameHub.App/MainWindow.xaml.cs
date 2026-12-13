using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.App.ViewModels;
using FrameHub.Core.Logging;
using FrameHub.Core.Models;
using FrameHub.Core.Services;
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace FrameHub.App;

public partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    private enum ShutdownState
    {
        NotStarted,
        InProgress,
        Completed
    }

    private readonly TrayIconController _trayIcon;

    private bool _isExitRequested;
    private bool _isHidingToTray;
    private ShutdownState _shutdownState = ShutdownState.NotStarted;
    private WindowState _lastNonMinimizedWindowState = WindowState.Normal;
    private GlobalHotkeyService? _globalHotkeyService;
    private readonly SessionCloseGate _closeGate;
    private readonly SessionCloseDialogs _closeDialogs;

    private ShellViewModel? ViewModel => DataContext as ShellViewModel;

    public MainWindow()
    {
        InitializeComponent();
        _trayIcon = new TrayIconController(() => ViewModel, new TrayIconActions(
            Open: RestoreAndActivate,
            OpenPage: page =>
            {
                RestoreAndActivate();
                ViewModel?.NavigateTo(page);
            },
            Restart: RestartApplication,
            Exit: ExitApplication,
            ShouldStayVisible: ShouldKeepTrayIconVisible));
        var shellViewModel = new ShellViewModel();
        DataContext = shellViewModel;
        shellViewModel.UiLanguageChanged += (_, _) => _trayIcon.RefreshTexts();
        shellViewModel.UserNotificationRequested += _trayIcon.ShowNotification;
        shellViewModel.AboutRequested += ShowAboutDialog;
        shellViewModel.Settings.NormalRestartRequested += RestartApplication;
        _closeDialogs = new SessionCloseDialogs(this, shellViewModel, RestoreAndActivate);
        _closeGate = new SessionCloseGate(
            () => shellViewModel.Runtime.EndSessionForCloseAsync(),
            () =>
            {
                _isExitRequested = false;
                shellViewModel.Runtime.SessionOptimizationCoordinator.CancelClose();
            });
        shellViewModel.Settings.AdminRestartRequested += async () => await _closeGate.RestartElevatedAsync(
            shellViewModel.Runtime.SettingsService.IsRunAsAdmin(),
            shellViewModel.Runtime.SettingsService.RestartAsAdmin,
            _closeDialogs.ReportRestartRefused);
        shellViewModel.UpdateAvailableRequested += ShowUpdateDialog;
        shellViewModel.Runtime.RuntimeStateChanged += (_, _) => ApplyBenchmarkHotkeyRegistration();
        Loaded += MainWindow_Loaded;
        SourceInitialized += (_, _) =>
        {
            ApplyNativeFrame();
            HwndSource? source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            if (source is not null)
            {
                // FH-100-001: constrain borderless maximization to the current
                // monitor work area (see WndProc/WM_GETMINMAXINFO below).
                // Coexists with GlobalHotkeyService's own hook (chained).
                source.AddHook(WndProc);
                _globalHotkeyService = new GlobalHotkeyService(source);
                _globalHotkeyService.HotkeyPressed += async (_, _) =>
                {
                    if (ViewModel is ShellViewModel shell) await shell.HandleBenchmarkHotkeyAsync();
                };
                ApplyBenchmarkHotkeyRegistration();
            }
        };
        StateChanged += MainWindow_StateChanged;
        SizeChanged += (_, _) => UpdateResponsiveShell();
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwcpRound = 2;

    /// <summary>Windows 11 (build 22000+) supports DWM-drawn borders and rounded corners.</summary>
    internal static bool SupportsNativeFrame => Environment.OSVersion.Version.Build >= 22000;

    /// <summary>COLORREF is 0x00BBGGRR.</summary>
    internal static int ToColorRef(System.Windows.Media.Color color) => color.R | (color.G << 8) | (color.B << 16);

    /// <summary>
    /// Lets the system draw the window border (theme border colour) and round the corners, so
    /// the frame stays one crisp device pixel at every scale. Windows 10 ignores these
    /// attributes; there the WPF border is shown instead.
    /// </summary>
    private void ApplyNativeFrame()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        if (!SupportsNativeFrame)
        {
            WindowFrame.BorderThickness = new Thickness(1);
            return;
        }

        try
        {
            int dark = 1;
            DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            int corners = DwmwcpRound;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref corners, sizeof(int));
            if (TryFindResource("ColorBorderSubtle") is System.Windows.Media.Color border)
            {
                int borderColor = ToColorRef(border);
                DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderColor, sizeof(int));
            }

            if (TryFindResource("ColorTitlebar") is System.Windows.Media.Color caption)
            {
                int captionColor = ToColorRef(caption);
                DwmSetWindowAttribute(hwnd, DwmwaCaptionColor, ref captionColor, sizeof(int));
            }
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Debug($"Native window frame unavailable: {ex.Message}");
            WindowFrame.BorderThickness = new Thickness(1);
        }
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        UpdateResponsiveShell();
        _trayIcon.Initialize();
        ApplyStartupWindowBehavior();
        RunAutomaticUpdateCheck();
        SignalRestartReadiness();
        ShowFirstRunWizardIfNeeded();
    }

    /// <summary>
    /// First-run setup wizard (fresh installs and interrupted onboardings).
    /// Never breaks startup: any failure is logged and the app continues with
    /// safe defaults. If the window started hidden (tray/minimized), it is
    /// restored first so the modal wizard has a visible owner.
    /// </summary>
    private void ShowFirstRunWizardIfNeeded()
    {
        try
        {
            if (ViewModel?.Runtime.IsFirstRun != true) return;
            if (!IsVisible) RestoreAndActivate();
            var wizard = new FirstRunSetupViewModel(ViewModel.Localization, ViewModel.Runtime);
            Views.FirstRunSetupWindow.Present(this, wizard);
        }
        catch (Exception ex)
        {
            LoggerService.Instance.Warn($"First-run wizard could not be shown: {ex.Message}");
        }
    }

    /// <summary>
    /// Successor side of the restart readiness handshake (QA R1 P2): when this
    /// instance was started as a cooperative-restart successor
    /// (<c>--restarted</c>), the predecessor waits for this marker instead of
    /// trusting process liveness. Written once the window is loaded (settings
    /// applied, Companion sync attempted — with bounded retry still draining in
    /// the background on port collision). Best-effort, never throws.
    /// </summary>
    private void SignalRestartReadiness()
    {
        try
        {
            bool restarted = Environment.GetCommandLineArgs()
                .Any(arg => string.Equals(arg?.Trim(), SettingsService.RestartedFlag, StringComparison.OrdinalIgnoreCase));
            if (restarted)
            {
                SettingsService.WriteSuccessorReadyMarker(Environment.ProcessId);
            }
        }
        catch { }
    }

    private void ApplyStartupWindowBehavior()
    {
        var args = Environment.GetCommandLineArgs();
        bool startToTray = args.Any(a => a.Equals("--tray", StringComparison.OrdinalIgnoreCase));
        bool startMinimizedArg = args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        if (startToTray)
        {
            HideToTray();
            return;
        }

        if (startMinimizedArg)
        {
            WindowState = WindowState.Minimized;
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;

        if (e.ClickCount == 2)
        {
            ToggleWindowState();
            return;
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch
            {
                // DragMove can throw if the mouse state changes during window chrome processing.
            }
        }
    }

    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.Runtime.Settings.MinimizeToTray == true)
        {
            HideToTray();
            return;
        }

        WindowState = WindowState.Minimized;
    }

    private void MaximizeRestoreButton_Click(object sender, RoutedEventArgs e)
    {
        ToggleWindowState();
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel?.Runtime.Settings.CloseToTray == true)
        {
            HideToTray();
            return;
        }

        _isExitRequested = true;
        Close();
    }

    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Normal || WindowState == WindowState.Maximized)
        {
            _lastNonMinimizedWindowState = WindowState;
        }

        if (WindowState == WindowState.Minimized && ViewModel?.Runtime.Settings.MinimizeToTray == true)
        {
            HideToTray();
        }

        RunAutomaticUpdateCheck();
    }

    /// <summary>
    /// FH-100-001: trivial Normal↔Maximized toggle. Maximized geometry is owned
    /// by the <c>WM_GETMINMAXINFO</c> hook below (current monitor work area,
    /// DPI/taskbar aware) together with WindowChrome. No manual
    /// MaxWidth/MaxHeight clamp: constraining the whole window (incl. resize
    /// border) to the work-area size shrinks the client by ~1 px (white bleed)
    /// and a sticky clamp pollutes restore bounds.
    /// Snap (Win+arrows) stays with the OS window manager.
    /// </summary>
    private void ToggleWindowState()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    }

    // FH-100-001: borderless (WindowStyle=None) maximization must cover the
    // current monitor WORK area (rcWork: taskbar/dock aware), not the full
    // monitor rect. Without this hook WPF maximizes to the monitor bounds and
    // the bottom ~48 px of content (footer, "Przywróć sesję") hides behind the
    // topmost taskbar. Both MINMAXINFO and MONITORINFO are device pixels, so
    // the constraint is DPI/mixed-DPI safe with no hardcoded sizes or margins;
    // MonitorFromWindow keeps it per-monitor (nearest), never primary-only.
    private const int WmGetMinMaxInfo = 0x0024;
    private const uint MonitorDefaultToNearest = 0x00000002;

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Auto)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfo lpmi);

    [StructLayout(LayoutKind.Sequential)]
    private struct RectNative
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MonitorInfo
    {
        public int Size;
        public RectNative Monitor;
        public RectNative Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PointNative
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo
    {
        public PointNative Reserved;
        public PointNative MaxSize;
        public PointNative MaxPosition;
        public PointNative MinTrackSize;
        public PointNative MaxTrackSize;
    }

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmGetMinMaxInfo)
        {
            IntPtr monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero)
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(monitor, ref info))
                {
                    MinMaxInfo mmi = Marshal.PtrToStructure<MinMaxInfo>(lParam);
                    mmi.MaxPosition.X = Math.Abs(info.Work.Left - info.Monitor.Left);
                    mmi.MaxPosition.Y = Math.Abs(info.Work.Top - info.Monitor.Top);
                    mmi.MaxSize.X = Math.Abs(info.Work.Right - info.Work.Left);
                    mmi.MaxSize.Y = Math.Abs(info.Work.Bottom - info.Work.Top);
                    Marshal.StructureToPtr(mmi, lParam, true);
                    handled = true;
                }
            }
        }

        return IntPtr.Zero;
    }

    private void ApplyBenchmarkHotkeyRegistration()
    {
        if (_globalHotkeyService is null || ViewModel is not ShellViewModel shell) return;
        var settings = shell.Runtime.Settings;
        BenchmarkHotkeyGesture? gesture = BenchmarkHotkeyGesture.FromSettings(
            settings.BenchmarkHotkeyEnabled,
            settings.BenchmarkHotkeyModifiers,
            settings.BenchmarkHotkeyVirtualKey);
        bool registered = _globalHotkeyService.UpdateRegistration(gesture);
        if (gesture is not null && !registered) shell.ReportBenchmarkHotkeyRegistrationFailure();
    }

    private void ShowAboutDialog(string title)
    {
        if (ViewModel == null) return;
        string identity = string.Format(
            ViewModel.Localization.T("Shell.About.Message"),
            ViewModel.AppVersion,
            ViewModel.Localization.T("Footer.AuthorLabel"),
            ViewModel.Localization.T("Footer.Website"));
        var loc = ViewModel.Localization;
        ModernDialogService.ShowAbout(this, new AboutDialogContent(
            title,
            identity,
            new AboutDialogAction(loc.T("Footer.Support"), () => ExternalLinkService.TryOpen(FrameHubExternalLink.Support)),
            new AboutDialogAction(ViewModel.Settings.OpenThirdPartyNoticesText, () => ViewModel.Settings.OpenThirdPartyNoticesCommand.Execute(null)),
            new[]
            {
                CommandLink(loc.T("Footer.AuthorLabel"), ViewModel.OpenAuthorCommand),
                CommandLink(loc.T("Footer.Website"), ViewModel.OpenWebsiteCommand),
                CommandLink(loc.T("Footer.Repository"), ViewModel.OpenRepositoryCommand),
                CommandLink(ViewModel.StudioLabel, ViewModel.OpenStudioCommand)
            }));
    }

    private static AboutDialogAction CommandLink(string text, System.Windows.Input.ICommand command)
        => new(text, () => { if (command.CanExecute(null)) command.Execute(null); });

    /// <summary>
    /// True while the client area is narrower than 1100 DIP: the single sidebar
    /// collapses to the 64 DIP icon rail (tooltips + automation names preserved,
    /// full names available in the rail drawer). Threshold is evaluated on client
    /// width (window minus 1 DIP border each side).
    /// </summary>
    public static readonly DependencyProperty IsNarrowWindowProperty =
        DependencyProperty.Register(nameof(IsNarrowWindow), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    public bool IsNarrowWindow
    {
        get => (bool)GetValue(IsNarrowWindowProperty);
        set => SetValue(IsNarrowWindowProperty, value);
    }

    /// <summary>
    /// True while the window is too short for secondary chrome (min-window 880x460).
    /// Navigation and all actions stay visible; only decorative density adapts.
    /// </summary>
    public static readonly DependencyProperty IsShortHeightProperty =
        DependencyProperty.Register(nameof(IsShortHeight), typeof(bool), typeof(MainWindow), new PropertyMetadata(false));

    public bool IsShortHeight
    {
        get => (bool)GetValue(IsShortHeightProperty);
        set => SetValue(IsShortHeightProperty, value);
    }

    private void UpdateResponsiveShell()
    {
        double clientWidth = ActualWidth > 0 ? ActualWidth - 2 : 0;
        bool compact = clientWidth > 0 && clientWidth < 1100;
        ContentHost.Margin = compact ? new Thickness(16, 16, 16, 20) : new Thickness(24, 20, 24, 24);
        IsNarrowWindow = compact;
        IsShortHeight = ActualHeight > 0 && ActualHeight < 620;
    }

    /// <summary>
    /// Rail drawer keyboard contract: Escape closes the overlay and returns focus to
    /// the rail menu button. Activation inside the drawer navigates and closes it.
    /// Focus may rest on the menu button itself (it keeps focus after the toggle
    /// click), so Escape is handled both on the popup and on the button.
    /// </summary>
    internal bool CloseRailMenuFromKeyboard()
    {
        if (DataContext is ShellViewModel shell && shell.IsRailMenuOpen)
        {
            shell.IsRailMenuOpen = false;
            RailMenuButton.Focus();
            return true;
        }

        return false;
    }

    private void RailMenuPopup_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;
        if (CloseRailMenuFromKeyboard()) e.Handled = true;
    }

    private void RailMenuButton_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;
        if (CloseRailMenuFromKeyboard()) e.Handled = true;
    }

    /// <summary>
    /// When the drawer opens, move keyboard focus to its first focusable item so
    /// Escape and Tab always reach the drawer instead of stranding focus on the
    /// menu button that opened it.
    /// </summary>
    private void RailMenuPopup_Opened(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Loaded,
            new Action(FocusFirstRailDrawerItem));
    }

    private void FocusFirstRailDrawerItem()
    {
        if (RailMenuPopup.Child is not System.Windows.DependencyObject root) return;
        var pending = new System.Collections.Generic.Queue<System.Windows.DependencyObject>();
        pending.Enqueue(root);
        while (pending.Count > 0)
        {
            var current = pending.Dequeue();
            if (current is System.Windows.UIElement element && element.Focusable && element.IsEnabled && element.Focus())
            {
                return;
            }

            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(current);
            for (int i = 0; i < count; i++)
            {
                pending.Enqueue(System.Windows.Media.VisualTreeHelper.GetChild(current, i));
            }
        }
    }

    private void HideToTray()
    {
        _isHidingToTray = true;
        _trayIcon.Show();
        Hide();
        WindowState = WindowState.Minimized;
        _isHidingToTray = false;
    }

    public void RestoreAndActivate()
    {
        BringToForeground();

        // Two-phase restore: Windows notification overflow flyout retains foreground capture during
        // the initial synchronous MouseClick turn. Re-assert activation on the next dispatcher turn
        // so FrameHub reliably foregrounds on the very first left click.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
        {
            try
            {
                BringToForeground();
            }
            catch
            {
                // Best effort
            }
        }));

        RunAutomaticUpdateCheck();
    }

    private void BringToForeground()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized || WindowState != _lastNonMinimizedWindowState)
        {
            WindowState = _lastNonMinimizedWindowState;
        }
        Activate();

        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
            {
                BringWindowToTop(handle);
                SetForegroundWindow(handle);
            }
        }
        catch
        {
            // Best effort foreground activation
        }
    }

    /// <summary>
    /// Automatic update checks run only when the main window is actually presented to the user,
    /// never during hidden tray startup or while minimized. The once-per-process gate lives in
    /// ShellViewModel/UpdateCheckSession, so repeated presentations never repeat the check.
    /// </summary>
    private void RunAutomaticUpdateCheck()
    {
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        if (ViewModel is ShellViewModel shell)
        {
            _ = shell.RunAutomaticUpdateCheckIfEligibleAsync();
        }
    }

    private void ShowUpdateDialog(Core.Services.UpdateCheckResult result)
    {
        if (!IsVisible) return;
        Views.UpdateAvailableDialog.Present(this, result.LatestVersion, result.ReleaseUrl, ViewModel!.Localization);
    }

    private bool ShouldKeepTrayIconVisible()
    {
        var settings = ViewModel?.Runtime.Settings;
        return settings?.MinimizeToTray == true || settings?.CloseToTray == true || IsVisible == false;
    }

    private async void ExitApplication()
    {
        if (!await _closeGate.MayExitAsync(_closeDialogs.ConfirmExit)) return;

        _isExitRequested = true;
        _trayIcon.Hide();
        _ = PerformGracefulShutdownAsync();
    }

    /// <summary>
    /// Cooperative restart (Researcher R1): start the verified successor FIRST,
    /// then run the standard graceful shutdown and exit. Any non-success start
    /// result aborts the restart — the running instance is never exited on a
    /// failed start, and a shutdown timeout is a loud error, never a blind kill.
    /// </summary>
    private async void RestartApplication()
    {
        if (ViewModel?.Runtime.SettingsService is not { } settingsService)
        {
            LoggerService.Instance.Warn("Restart unavailable: settings service is not initialized.");
            return;
        }

        // Restored before the successor starts: it must not load a journal this instance is about to clear.
        if (!await _closeGate.MayRestartAsync(_closeDialogs.ReportRestartRefused)) return;

        string[] forwarded = SettingsService.BuildRestartForwardedArgs(
            Environment.GetCommandLineArgs().Skip(1));
        SettingsService.RestartResult result = settingsService.TryStartSuccessorProcess(forwarded);
        if (result.Status != SettingsService.RestartStatus.Started)
        {
            string reason = result.Error ?? result.Status.ToString();
            LoggerService.Instance.Warn($"Restart aborted: {reason}.");
            try { ViewModel?.Runtime.AddActivity(string.Format(ViewModel.Localization.T("Shell.Restart.Aborted"), reason), "Warn"); }
            catch { }
            _closeGate.Reopen();
            return;
        }

        // Readiness handshake (QA R1 P2): the successor was started with
        // --restarted and writes its ready marker once its main window reaches
        // the loaded state (settings applied, Companion sync attempted). Wait
        // for the marker — not mere process liveness — then report the outcome.
        // A living process without a marker, or an early exit, releases the
        // single-flight so retry is a fresh attempt.
        if (result.ProcessId is int successorPid)
        {
            _ = Task.Run(() =>
            {
                bool ready = SettingsService.WaitForSuccessorReady(successorPid, TimeSpan.FromSeconds(20));
                try { SettingsService.ClearSuccessorReadyMarker(successorPid); } catch { }
                if (ready)
                {
                    LoggerService.Instance.Info($"Restart successor (PID {successorPid}) signalled ready.");
                    try { ViewModel?.Runtime.AddActivity(string.Format(ViewModel.Localization.T("Shell.Restart.SuccessorReady"), successorPid), "Info"); }
                    catch { }
                    return;
                }

                try { settingsService.ResetRestartState(); } catch { }
                if (!SettingsService.IsSuccessorAlive(successorPid, TimeSpan.Zero))
                {
                    LoggerService.Instance.Warn($"Restart successor (PID {successorPid}) exited within seconds of launch.");
                    try { ViewModel?.Runtime.AddActivity(ViewModel.Localization.T("Shell.Restart.SuccessorDied"), "Warn"); }
                    catch { }
                }
                else
                {
                    LoggerService.Instance.Warn($"Restart successor (PID {successorPid}) is alive but never signalled ready within 20 s.");
                    try { ViewModel?.Runtime.AddActivity(string.Format(ViewModel.Localization.T("Shell.Restart.SuccessorTimeout"), successorPid), "Warn"); }
                    catch { }
                }
            });
        }

        _isExitRequested = true;
        _trayIcon.Hide();
        _ = PerformGracefulShutdownAsync();
    }

    /// <summary>
    /// Total wall-clock envelope for cooperative shutdown, shared with
    /// <see cref="ShellViewModel.ShutdownAsync(CancellationToken, TimeSpan)"/>.
    /// When the deadline expires the window closes regardless (fail-safe: session
    /// WAL and recovery are protected); background disposal keeps draining.
    /// </summary>
    private static readonly TimeSpan ShutdownBudget = AppRuntimeService.DefaultShutdownBudget;

    private async Task PerformGracefulShutdownAsync()
    {
        if (_shutdownState != ShutdownState.NotStarted) return;
        _shutdownState = ShutdownState.InProgress;

        _globalHotkeyService?.Dispose();
        _globalHotkeyService = null;

        _trayIcon.Hide();

        Hide();

        if (ViewModel is ShellViewModel shell)
        {
            using var shutdownCts = new CancellationTokenSource(ShutdownBudget);
            try
            {
                await Task.Run(async () => await shell.ShutdownAsync(shutdownCts.Token, ShutdownBudget).ConfigureAwait(false), shutdownCts.Token);
            }
            catch (OperationCanceledException)
            {
                LoggerService.Instance.Warn("Graceful application shutdown deadline exceeded.");
                RecoverRestartAfterFailedShutdown("shutdown deadline exceeded");
            }
            catch (Exception ex)
            {
                LoggerService.Instance.Warn($"Error during application shutdown: {ex.Message}");
                RecoverRestartAfterFailedShutdown(ex.Message);
            }
        }

        _shutdownState = ShutdownState.Completed;
        Close();
    }

    /// <summary>
    /// QA P3.1: if a restart successor was started but this instance failed to
    /// shut down (timeout/error above), the old instance keeps running — release
    /// the restart single-flight so a retry is a fresh attempt instead of a
    /// permanent <c>AlreadyInProgress</c>, and leave user-visible feedback.
    /// Harmless on a plain exit (the process is going away anyway).
    /// </summary>
    private void RecoverRestartAfterFailedShutdown(string reason)
    {
        try
        {
            if (ViewModel?.Runtime.SettingsService is { } settingsService)
            {
                settingsService.ResetRestartState();
            }
            try { ViewModel?.Runtime.AddActivity(string.Format(ViewModel.Localization.T("Shell.Restart.Incomplete"), reason), "Warn"); }
            catch { }
        }
        catch { }
    }

    private bool ShouldHideInsteadOfClosing
    {
        get
        {
            if (_isExitRequested || _isHidingToTray) return false;
            return ViewModel?.Runtime.Settings.CloseToTray == true;
        }
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (ShouldHideInsteadOfClosing)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        if (_shutdownState == ShutdownState.NotStarted)
        {
            e.Cancel = true;
            // Windows logging off or shutting down leaves no time for a dialog; only the teardown runs.
            if ((System.Windows.Application.Current as App)?.IsWindowsSessionEnding == true) _ = PerformGracefulShutdownAsync();
            else ExitApplication();
            return;
        }

        if (_shutdownState == ShutdownState.InProgress)
        {
            e.Cancel = true;
            return;
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _globalHotkeyService?.Dispose();
        _globalHotkeyService = null;
        _trayIcon.Dispose();

        if (DataContext is IDisposable disposable)
        {
            disposable.Dispose();
        }

        base.OnClosed(e);
    }
}
