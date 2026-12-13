using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.Core.Models;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services;

namespace FrameHub.App.ViewModels.Library;

public sealed class LibraryItemViewModel : ViewModelBase
{
    private readonly LocalizationService _localization;
    private readonly Func<IReadOnlyList<ProcessProfile>> _profilesProvider;
    private readonly Action? _saveItem;
    private bool _isRunning;
    private bool _isOptimized;

    public LibraryItem Item { get; }

    public string Id => Item.Id;
    public string DisplayName => Item.DisplayName;
    public string SourceText
    {
        get
        {
            // QA R2 F1: raw enum names ("Manual", "CustomFolder") leaked into the
            // PL UI. Localize via Library.Source.* (glossary-aligned with
            // Benchmark.Source.*); fall back to the enum name only for unknown
            // future values so the badge never renders empty.
            string key = $"Library.Source.{Item.Source}";
            string value = _localization.T(key);
            return value == key ? Item.Source.ToString() : value;
        }
    }
    public string TypeText => _localization.T($"Library.Type.{Item.Type}");
    public string ProcessName => string.IsNullOrWhiteSpace(Item.ProcessName) ? _localization.T("Library.NotConfigured") : Item.ProcessName!;
    public string ExecutablePath => string.IsNullOrWhiteSpace(Item.ExecutablePath) ? _localization.T("Library.ExeMissing") : Item.ExecutablePath!;
    public string InstallPath => string.IsNullOrWhiteSpace(Item.InstallPath) ? "—" : Item.InstallPath!;
    public string ProfileText => HasLinkedProfile ? _localization.T("Library.ProfileLinked") : _localization.T("Library.ProfileMissing");
    public string StatusText => IsExecutableMissing
        ? _localization.T("Library.ExeMissingStatus")
        : IsOptimized
            ? _localization.T("Library.Status.Optimized")
            : IsRunning
                ? _localization.T("Library.Status.Running")
                : _localization.T("Library.Status.NotRunning");
    public bool IsExecutableMissing => !string.IsNullOrWhiteSpace(Item.ExecutablePath) && !File.Exists(Item.LaunchPath ?? Item.ExecutablePath);

    // An entry whose game file is gone is not ready: it used to count towards "N/N ready" while
    // the same row said "Game file not found".
    public bool IsReady => !IsExecutableMissing && (!string.IsNullOrWhiteSpace(Item.ProcessName) || !string.IsNullOrWhiteSpace(Item.ExecutablePath));
    public bool IsBackgroundApp => Item.Type == LibraryItemType.BackgroundApp;
    public bool AllowRemoteControl
    {
        get => Item.AllowRemoteControl;
        set
        {
            if (Item.AllowRemoteControl == value) return;
            Item.AllowRemoteControl = value;
            OnPropertyChanged();
            _saveItem?.Invoke();
        }
    }
    public bool HasLinkedProfile
    {
        get
        {
            var profiles = _profilesProvider();
            if (!string.IsNullOrWhiteSpace(Item.LinkedProfileId) && profiles.Any(p => p.Id.Equals(Item.LinkedProfileId, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (profiles.Any(p => p.LibraryItemId?.Equals(Item.Id, StringComparison.OrdinalIgnoreCase) == true))
            {
                return true;
            }

            return profiles.Any(p => ProfileService.MatchesIdentity(p, Item.ProcessName, Item.ExecutablePath));
        }
    }

    public bool IsRunning
    {
        get => _isRunning;
        private set => SetProperty(ref _isRunning, value);
    }

    public bool IsOptimized
    {
        get => _isOptimized;
        private set => SetProperty(ref _isOptimized, value);
    }

    public string Initials => GameArt.Initials(DisplayName);

    /// <summary>The one fact a cover tile states under the name, with the tone it is drawn in.</summary>
    public string TileNote => _localization.T(TileState.Key);
    public string TileTone => TileState.Tone;

    private (string Key, string Tone) TileState
    {
        get
        {
            if (IsExecutableMissing) return ("Library.Tile.Missing", "Warning");
            if (Item.Source == LibrarySource.Riot) return ("Library.Tile.Riot", "Muted");
            if (IsRunning) return ("Library.Status.Running", "Good");
            return HasLinkedProfile ? ("Library.Tile.Profile", "Good") : ("Library.Tile.NoProfile", "Muted");
        }
    }

    public ImageSource? IconSource
    {
        get
        {
            string? path = !string.IsNullOrWhiteSpace(Item.IconPath) ? Item.IconPath : Item.ExecutablePath;
            return GameIconCache.GetOrLoad(path, 28);
        }
    }

    public LibraryItemViewModel(
        LibraryItem item,
        LocalizationService localization,
        Func<IReadOnlyList<ProcessProfile>> profilesProvider,
        Action? saveItem = null)
    {
        Item = item;
        _localization = localization;
        _profilesProvider = profilesProvider;
        _saveItem = saveItem;
    }

    public void UpdateRuntimeState(bool running)
    {
        IsRunning = running;
        IsOptimized = running && HasLinkedProfile;
        if (running) Item.LastSeenRunningAt = DateTime.UtcNow;

        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(ProfileText));
        RaiseTileState();
    }

    private void RaiseTileState()
    {
        OnPropertyChanged(nameof(TileNote));
        OnPropertyChanged(nameof(TileTone));
    }

    public void RefreshTexts()
    {
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(TypeText));
        OnPropertyChanged(nameof(ProcessName));
        OnPropertyChanged(nameof(ExecutablePath));
        OnPropertyChanged(nameof(ProfileText));
        OnPropertyChanged(nameof(StatusText));
        RaiseTileState();
    }
}
