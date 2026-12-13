using System.Windows;
using FrameHub.App.ViewModels;
using FrameHub.Core.Logging;

namespace FrameHub.App.Services;

/// <summary>What the user sees when the session could not be restored before closing.</summary>
internal sealed class SessionCloseDialogs(Window owner, ShellViewModel shell, Action bringToFront)
{
    /// <summary>True when the user accepts exiting while recovery stays pending.</summary>
    public bool ConfirmExit(SessionOptimizationRestoreResult failure)
    {
        LoggerService.Instance.Warn($"Exit: the session could not be restored ({failure.ErrorCode}).");
        bringToFront();
        bool exit = ModernDialogService.ShowWarningConfirm(
            owner,
            new ConfirmationDialogText(
                Text("Shell.Close.RestoreFailed.Title"),
                string.Format(Text("Shell.Close.RestoreFailed.Exit"), failure.ErrorCode),
                Text("Shell.Close.RestoreFailed.ExitAnyway"),
                Text("Dialog.Cancel"),
                "IconPower"));
        if (!exit) shell.NavigateTo("Session");
        return exit;
    }

    public void ReportRestartRefused(SessionOptimizationRestoreResult failure)
    {
        string message = string.Format(Text("Shell.Close.RestoreFailed.Restart"), failure.ErrorCode);
        LoggerService.Instance.Warn($"Restart refused: the session could not be restored ({failure.ErrorCode}).");
        shell.Runtime.AddActivity(message, "Warn");
        bringToFront();
        ModernDialogService.ShowInfo(owner, Text("Shell.Close.RestoreFailed.Title"), "[WARN] " + message);
        shell.NavigateTo("Session");
    }

    private string Text(string key) => shell.Localization.T(key);
}
