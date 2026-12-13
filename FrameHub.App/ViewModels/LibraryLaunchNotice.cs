using System.IO;
using FrameHub.App.Services;
using FrameHub.App.ViewModels.Library;

namespace FrameHub.App.ViewModels;

/// <summary>Why the last launch from the library failed, shown above the catalogue.</summary>
public sealed record LibraryLaunchNotice(LibraryItemViewModel Target, string Title, string Detail, string RemoveText)
{
    internal static LibraryLaunchNotice For(LocalizationService text, LibraryItemViewModel target, string? errorCode)
    {
        bool fileMissing = errorCode is "executable_missing" or "launch_target_missing";
        string file = Path.GetFileName(target.Item.ExecutablePath ?? string.Empty);
        string detail = fileMissing && file.Length > 0 ? string.Format(text.T("Library.Notice.MissingFile"), file) : string.Empty;
        return new(target, text.T("Library.LaunchFailed"), detail, text.T("Library.Notice.Remove"));
    }
}
