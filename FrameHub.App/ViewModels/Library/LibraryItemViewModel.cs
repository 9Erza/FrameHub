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
    private readonly Func<IReadOnlyList<CoreInfo>> _coresProvider;
    private LibraryLastCapture? _lastCapture;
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
    public bool HasLinkedProfile => LinkedProfile is not null;

    /// <summary>The profile this item runs with: by stored id, by library id, then by process identity.</summary>
    public ProcessProfile? LinkedProfile
    {
        get
        {
            var profiles = _profilesProvider();
            var byId = string.IsNullOrWhiteSpace(Item.LinkedProfileId)
                ? null
                : profiles.FirstOrDefault(p => p.Id.Equals(Item.LinkedProfileId, StringComparison.OrdinalIgnoreCase));

            return byId
                ?? profiles.FirstOrDefault(p => p.LibraryItemId?.Equals(Item.Id, StringComparison.OrdinalIgnoreCase) == true)
                ?? profiles.FirstOrDefault(p => ProfileService.MatchesIdentity(p, Item.ProcessName, Item.ExecutablePath));
        }
    }

    public string CpuColumnText
    {
        get
        {
            if (Item.Source == LibrarySource.Riot) return _localization.T("Library.Cpu.Unavailable");
            if (LinkedProfile is not { } profile) return "—";
            (string key, int count) = CpuSelectionLabel.Describe(profile, _coresProvider());
            return string.Format(_localization.UiCulture, _localization.T(key), count);
        }
    }

    public string StatusColumnText => _localization.T(StatusColumn.Key);
    public string StatusColumnTone => StatusColumn.Tone;

    private (string Key, string Tone) StatusColumn
    {
        get
        {
            if (IsExecutableMissing || Item.Source == LibrarySource.Riot || IsRunning) return TileState;
            return IsReady ? ("Library.Column.Ready", "Good") : ("Library.NotConfigured", "Muted");
        }
    }

    public string AverageFpsText => _lastCapture is null ? "—" : _lastCapture.AverageFps.ToString("N0", _localization.UiCulture);
    public string LastCaptureText => _lastCapture is null ? "—" : _lastCapture.StartUtc.ToLocalTime().ToString("d", _localization.UiCulture);

    public void SetLastCapture(LibraryLastCapture? capture)
    {
        _lastCapture = capture;
        OnPropertyChanged(nameof(AverageFpsText));
        OnPropertyChanged(nameof(LastCaptureText));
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
        Action? saveItem = null,
        Func<IReadOnlyList<CoreInfo>>? coresProvider = null)
    {
        _coresProvider = coresProvider ?? (() => Array.Empty<CoreInfo>());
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
        OnPropertyChanged(nameof(CpuColumnText));
        OnPropertyChanged(nameof(StatusColumnText));
        OnPropertyChanged(nameof(StatusColumnTone));
        OnPropertyChanged(nameof(AverageFpsText));
        OnPropertyChanged(nameof(LastCaptureText));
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
