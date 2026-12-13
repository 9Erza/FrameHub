using FrameHub.App.Helpers;
using FrameHub.App.Services;
using FrameHub.App.ViewModels.GameOptimization;
using FrameHub.Core.Models.GameOptimization;
using FrameHub.Core.Services.GameOptimization;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Input;
using System.Windows.Threading;

namespace FrameHub.App.ViewModels.Library;

public sealed class Cs2OptimizationViewModel : ViewModelBase, IDisposable
{
    private enum Cs2ConfigOperation
    {
        LoadAutoexec,
        SaveAutoexec,
        ClearAutoexecEditor,
        InsertRadarSettings,
        InsertConsoleSetting,
        InsertFpsMax,
        InsertSensitivity,
        InsertVolume,
        InsertSmokeBind,
        InsertFlashBind,
        InsertMolotovBind,
        InsertHeBind,
        InsertVoiceBind,
        InsertJumpBind,
        InsertCustomBind,
        BackupConfig,
        ApplyGraphicsPreset,
        RestoreBackup
    }

    private enum Cs2AutoexecLoadMode { ReadExisting, CreateIfMissing }
    private enum Cs2AutoexecCategory { General, Qol, Binds, CustomBinds }
    private enum Cs2DisplaySetting { Resolution, DisplayMode, VSync }

    private const string FpsMaxFallback = "500";
    private const string MouseSensitivityFallback = "0.5";
    private const string VolumeFallback = "0.1";
    private const string SmokeKeyFallback = "z";
    private const string FlashKeyFallback = "x";
    private const string MolotovKeyFallback = "c";
    private const string HeKeyFallback = "v";
    private const string VoiceKeyFallback = "k";
    private const string RadarScaleFallback = "0.3";
    private static readonly HashSet<string> DisplayPreferenceKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "cs2.resolution",
        "cs2.display_mode"
    };
    private static readonly IReadOnlyDictionary<Cs2ConfigOperation, string> OperationNames = new Dictionary<Cs2ConfigOperation, string>
    {
        [Cs2ConfigOperation.LoadAutoexec] = "load autoexec.cfg",
        [Cs2ConfigOperation.SaveAutoexec] = "save autoexec.cfg",
        [Cs2ConfigOperation.ClearAutoexecEditor] = "clear autoexec.cfg editor",
        [Cs2ConfigOperation.InsertRadarSettings] = "insert radar settings",
        [Cs2ConfigOperation.InsertConsoleSetting] = "insert console setting",
        [Cs2ConfigOperation.InsertFpsMax] = "insert fps_max",
        [Cs2ConfigOperation.InsertSensitivity] = "insert sensitivity",
        [Cs2ConfigOperation.InsertVolume] = "insert volume",
        [Cs2ConfigOperation.InsertSmokeBind] = "insert bind smoke",
        [Cs2ConfigOperation.InsertFlashBind] = "insert bind flash",
        [Cs2ConfigOperation.InsertMolotovBind] = "insert bind molotov",
        [Cs2ConfigOperation.InsertHeBind] = "insert bind he",
        [Cs2ConfigOperation.InsertVoiceBind] = "insert bind voice",
        [Cs2ConfigOperation.InsertJumpBind] = "insert jump bind",
        [Cs2ConfigOperation.InsertCustomBind] = "insert custom bind",
        [Cs2ConfigOperation.BackupConfig] = "backup CS2 config",
        [Cs2ConfigOperation.ApplyGraphicsPreset] = "apply CS2 graphics preset",
        [Cs2ConfigOperation.RestoreBackup] = "restore CS2 backup"
    };

    private readonly LocalizationService _localization;
    private readonly AppRuntimeService _runtime;
    private readonly Cs2OptimizationService _cs2Service;
    private readonly Action _backToLibrary;
    private readonly DispatcherTimer _cs2ProcessTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private LibraryItemViewModel? _selectedLibraryItem;
    private Cs2ConfigAnalysis? _cs2Analysis;
    private GameOptimizationPreset? _selectedCs2Preset;
    private SteamUserdataAccountCandidate? _selectedCs2Account;
    private bool _suppressCs2PresetRefresh;
    private bool _isCs2Running;
    private bool _disposed;
    private string _cs2StatusMessage = string.Empty;
    private string _cs2AutoexecText = string.Empty;
    private string _savedAutoexecText = string.Empty;
    private string _cs2RadarScale = string.Empty;
    private string _cs2AutoexecStatusMessage = string.Empty;
    private string _selectedCs2FpsMax = string.Empty;
    private string _cs2MouseSensitivity = string.Empty;
    private string _cs2Volume = string.Empty;
    private string _cs2SmokeKey = string.Empty;
    private string _cs2FlashKey = string.Empty;
    private string _cs2MolotovKey = string.Empty;
    private string _cs2HeKey = string.Empty;
    private string _cs2VoiceKey = string.Empty;
    private string _selectedCs2JumpBindMode = "Oba";
    private string _cs2CustomBindKey = string.Empty;
    private string _cs2CustomBindCommandText = string.Empty;

    public Cs2OptimizationViewModel(
        LocalizationService localization,
        AppRuntimeService runtime,
        Cs2OptimizationService cs2Service,
        Action backToLibrary)
    {
        _localization = localization;
        _runtime = runtime;
        _cs2Service = cs2Service;
        _backToLibrary = backToLibrary;
        RefreshJumpBindModes();

        ScanCs2Command = new RelayCommand(_ => AnalyzeCs2IfSelected(), CanScanCs2);
        BackupCs2Command = new RelayCommand(_ => BackupCs2(), CanBackupCs2);
        ApplyCs2PresetCommand = new RelayCommand(_ => ApplyCs2Preset(), CanApplyCs2Preset);
        RestoreCs2BackupCommand = CreateEditableCommand(RestoreLatestCs2Backup);
        LoadCs2AutoexecCommand = CreateEditableCommand(() => LoadCs2Autoexec(Cs2AutoexecLoadMode.CreateIfMissing));
        SaveCs2AutoexecCommand = CreateEditableCommand(SaveCs2Autoexec);
        OpenCs2AutoexecFolderCommand = new RelayCommand(_ => OpenCs2AutoexecFolder(), CanOpenAutoexecFolder);
        InsertCs2RadarCommand = CreateEditableCommand(InsertCs2RadarSettings);
        InsertCs2FpsMaxCommand = CreateEditableCommand(InsertCs2FpsMax);
        BackToLibraryCommand = new RelayCommand(_ => _backToLibrary());
        ClearCs2AutoexecCommand = CreateEditableCommand(ClearCs2Autoexec);
        InsertCs2SensitivityCommand = CreateEditableCommand(InsertCs2Sensitivity);
        InsertCs2VolumeCommand = CreateEditableCommand(InsertCs2Volume);
        InsertCs2ConsoleCommand = CreateEditableCommand(InsertCs2Console);
        InsertCs2SmokeBindCommand = CreateEditableCommand(() => InsertCs2Bind(Cs2SmokeKey, Cs2ConfigOperation.InsertSmokeBind));
        InsertCs2FlashBindCommand = CreateEditableCommand(() => InsertCs2Bind(Cs2FlashKey, Cs2ConfigOperation.InsertFlashBind));
        InsertCs2MolotovBindCommand = CreateEditableCommand(() => InsertCs2Bind(Cs2MolotovKey, Cs2ConfigOperation.InsertMolotovBind));
        InsertCs2HeBindCommand = CreateEditableCommand(() => InsertCs2Bind(Cs2HeKey, Cs2ConfigOperation.InsertHeBind));
        InsertCs2VoiceBindCommand = CreateEditableCommand(() => InsertCs2Bind(Cs2VoiceKey, Cs2ConfigOperation.InsertVoiceBind));
        InsertCs2JumpBindCommand = CreateEditableCommand(InsertCs2JumpBind);
        InsertCs2CustomBindCommand = CreateEditableCommand(InsertCs2CustomBind);
        _cs2ProcessTimer.Tick += OnCs2ProcessTimerTick;
    }

    private RelayCommand CreateEditableCommand(Action action) =>
        new(_ => action(), CanEditSelectedConfig);

    private bool CanScanCs2(object? _) => IsCs2Selected && !IsCs2Running;

    private bool CanBackupCs2(object? _) =>
        IsCs2Selected && _cs2Analysis?.Paths.IsComplete == true && CanEditCs2Config;

    private bool CanApplyCs2Preset(object? _) =>
        IsCs2Selected && SelectedCs2Preset != null && _cs2Analysis?.Paths.IsComplete == true && CanEditCs2Config;

    private bool CanEditSelectedConfig(object? _) => IsCs2Selected && CanEditCs2Config;

    private bool CanOpenAutoexecFolder(object? _) => IsCs2Selected;

    public string Cs2OptimizerTitle => _localization.T("CS2.Title");
    public string Cs2OptimizerSubtitle => _localization.T("CS2.Subtitle");
    public string ScanCs2Text => _localization.T("CS2.Scan");
    public string BackupCs2Text => _localization.T("CS2.Backup");
    public string ApplyCs2Text => _localization.T("CS2.ApplyPreset");
    public string ApplyCs2SelectionText
    {
        get
        {
            int count = Cs2SettingChanges.Count(x => x.IsSelected);
            return count == 0 ? ApplyCs2Text : string.Format(_localization.T("CS2.ApplySelected." + Helpers.PluralForm.Of(count)), count);
        }
    }
    public string Cs2SafetyNote => _localization.T("CS2.SafetyNote");
    public string QuickInsertsTitle => _localization.T("CS2.Autoexec.Quick");
    public string RadarScaleText => _localization.T("CS2.Autoexec.RadarScale");
    public string GrenadeBindsText => _localization.T("CS2.Autoexec.GrenadeBinds");
    public string VoiceBindGroupText => _localization.T("CS2.Autoexec.VoiceBind");
    public string JumpWheelText => _localization.T("CS2.Autoexec.JumpWheel");
    public string UnsavedText => _localization.T("CS2.Autoexec.Unsaved");
    public string LoadAutoexecText => _localization.T("CS2.Autoexec.Load");
    public string ClearShortText => _localization.T("CS2.Autoexec.Clear");
    public string SaveShortText => _localization.T("CS2.Autoexec.SaveShort");
    public string RestoreCs2Text => _localization.T("CS2.RestoreLatest");
    public string Cs2PresetText => _localization.T("CS2.Preset");
    public string Cs2OverviewTitle => _localization.T("CS2.OverviewTitle");
    public string Cs2ResolutionTitle => _localization.T("CS2.Card.Resolution");
    public string Cs2DisplayModeTitle => _localization.T("CS2.Card.DisplayMode");
    public string Cs2VsyncTitle => _localization.T("CS2.Card.VSync");
    public string Cs2BaselineTitle => _localization.T("CS2.Card.Baseline");
    public string Cs2ConfigPathLabel => _localization.T("CS2.ConfigPath");
    public string Cs2PresetDescription
    {
        get
        {
            if (SelectedCs2Preset == null) return _localization.T("CS2.PresetDescriptionFallback");
            string localized = _localization.T($"CS2.Preset.{SelectedCs2Preset.Id}.Description");
            return localized.StartsWith("CS2.Preset.", StringComparison.OrdinalIgnoreCase)
                ? SelectedCs2Preset.Description
                : localized;
        }
    }
    public string Cs2TableSettingHeader => _localization.T("CS2.Table.Setting");
    public string Cs2TableCurrentHeader => _localization.T("CS2.Table.Current");
    public string Cs2TableRecommendedHeader => _localization.T("CS2.Table.Recommended");
    public string Cs2TableSetHeader => _localization.T("CS2.Table.SetTo");
    public string Cs2SettingsListTitle => _localization.T("CS2.SettingsListTitle");
    public string Cs2SettingsListHint => _localization.T("CS2.SettingsListHint");
    public string Cs2AutoexecTitle => _localization.T("CS2.Autoexec.Title");
    public string Cs2AutoexecSubtitle => _localization.T("CS2.Autoexec.Subtitle");
    public string Cs2AutoexecPathLabel => _localization.T("CS2.Autoexec.Path");
    public string Cs2AutoexecOpenCreateText => _localization.T("CS2.Autoexec.OpenCreate");
    public string Cs2AutoexecSaveText => _localization.T("CS2.Autoexec.Save");
    public string Cs2AutoexecOpenFolderText => _localization.T("CS2.Autoexec.OpenFolder");
    public string Cs2AutoexecRadarText => _localization.T("CS2.Autoexec.AddRadar");
    public string Cs2AutoexecFpsLabel => _localization.T("CS2.Autoexec.FpsLabel");
    public string BackToLibraryText => IsPolish ? "Zamknij szczegóły" : "Close details";
    public string GraphicsTabTitle => IsPolish ? "Grafika CS2" : "CS2 graphics";
    public string ConfigTabTitle => IsPolish ? "Konfiguracja CS2" : "CS2 config";
    public string Cs2RunningLockText => IsPolish
        ? "CS2 jest uruchomiony — zamknij grę, zanim zmienisz ustawienia graficzne albo autoexec.cfg."
        : "CS2 is running — close the game before changing graphics settings or autoexec.cfg.";
    public string Cs2StoppedEditText => IsPolish
        ? "CS2 jest zamknięty — edycja configu jest odblokowana."
        : "CS2 is closed — config editing is unlocked.";
    public string AutoexecClearText => IsPolish ? "Wyczyść zawartość autoexec.cfg" : "Clear autoexec.cfg content";
    public string AutoexecGeneralSectionTitle => IsPolish ? "Ogólne ustawienia" : "General settings";
    public string AutoexecQolSectionTitle => IsPolish ? "Ułatwienia" : "Quality-of-life";
    public string AutoexecBindsSectionTitle => IsPolish ? "Bindy" : "Binds";
    public string AutoexecCustomBindTitle => IsPolish ? "Własny bind" : "Custom bind";
    public string AddText => IsPolish ? "Wstaw" : "Insert";
    public string FpsMaxPlaceholder => FpsMaxFallback;
    public string MouseSensitivityPlaceholder => MouseSensitivityFallback;
    public string VolumePlaceholder => VolumeFallback;
    public string RadarScalePlaceholder => RadarScaleFallback;
    public string SmokeKeyPlaceholder => SmokeKeyFallback;
    public string FlashKeyPlaceholder => FlashKeyFallback;
    public string MolotovKeyPlaceholder => MolotovKeyFallback;
    public string HeKeyPlaceholder => HeKeyFallback;
    public string VoiceKeyPlaceholder => VoiceKeyFallback;
    public string KeyText => IsPolish ? "Klawisz" : "Key";
    public string CommandText => IsPolish ? "Polecenie" : "Command";
    public string MouseSensitivityText => IsPolish ? "Czułość myszy" : "Mouse sensitivity";
    public string VolumeText => IsPolish ? "Głośność" : "Volume";
    public string AutoexecConsoleText => IsPolish ? "Włącz konsolę" : "Enable console";
    public string SmokeBindText => IsPolish ? "Dymny" : "Smoke";
    public string FlashBindText => IsPolish ? "Błyskowy" : "Flash";
    public string MolotovBindText => IsPolish ? "Molotov" : "Molotov";
    public string HeBindText => IsPolish ? "HE" : "HE";
    public string VoiceBindText => IsPolish ? "Mikrofon" : "Voice";
    public string JumpBindText => IsPolish ? "Skok" : "Jump";
    public string SmokeKeyTooltip => IsPolish ? "Klawisz granatu dymnego" : "Smoke key";
    public string FlashKeyTooltip => IsPolish ? "Klawisz granatu błyskowego" : "Flash key";
    public string MolotovKeyTooltip => IsPolish ? "Klawisz mołotowa" : "Molotov key";
    public string HeKeyTooltip => IsPolish ? "Klawisz granatu HE" : "HE key";
    public string VoiceKeyTooltip => IsPolish ? "Klawisz mikrofonu" : "Voice key";
    public string AutoexecPreviewTitle => IsPolish ? "Podgląd autoexec.cfg na żywo" : "Live autoexec.cfg preview";

    public ObservableCollection<GameOptimizationPreset> Cs2Presets { get; } = new();
    public ObservableCollection<Cs2SettingChangeViewModel> Cs2SettingChanges { get; } = new();
    public ObservableCollection<string> Cs2JumpBindModes { get; } = new() { "Oba", "Scroll w dół", "Scroll w górę" };
    public ObservableCollection<SteamUserdataAccountCandidate> Cs2Accounts { get; } = new();

    public ICommand ScanCs2Command { get; }
    public ICommand BackupCs2Command { get; }
    public ICommand ApplyCs2PresetCommand { get; }
    public ICommand RestoreCs2BackupCommand { get; }
    public ICommand LoadCs2AutoexecCommand { get; }
    public ICommand SaveCs2AutoexecCommand { get; }
    public ICommand OpenCs2AutoexecFolderCommand { get; }
    public ICommand InsertCs2RadarCommand { get; }
    public ICommand InsertCs2FpsMaxCommand { get; }
    public ICommand BackToLibraryCommand { get; }
    public ICommand ClearCs2AutoexecCommand { get; }
    public ICommand InsertCs2SensitivityCommand { get; }
    public ICommand InsertCs2VolumeCommand { get; }
    public ICommand InsertCs2ConsoleCommand { get; }
    public ICommand InsertCs2SmokeBindCommand { get; }
    public ICommand InsertCs2FlashBindCommand { get; }
    public ICommand InsertCs2MolotovBindCommand { get; }
    public ICommand InsertCs2HeBindCommand { get; }
    public ICommand InsertCs2VoiceBindCommand { get; }
    public ICommand InsertCs2JumpBindCommand { get; }
    public ICommand InsertCs2CustomBindCommand { get; }

    public LibraryItemViewModel? SelectedLibraryItem
    {
        get => _selectedLibraryItem;
        set
        {
            if (!SetProperty(ref _selectedLibraryItem, value)) return;
            AnalyzeCs2IfSelected();
            if (IsCs2Selected) _cs2ProcessTimer.Start();
            else _cs2ProcessTimer.Stop();
            RefreshCs2ProcessState();
            OnPropertyChanged(nameof(IsCs2Selected));
            System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool IsCs2Selected => _cs2Service.IsCs2LibraryItem(SelectedLibraryItem?.Item);
    public bool IsCs2Running
    {
        get => _isCs2Running;
        private set
        {
            if (!SetProperty(ref _isCs2Running, value)) return;
            OnPropertyChanged(nameof(CanEditCs2Config));
            OnPropertyChanged(nameof(Cs2EditLockMessage));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool NeedsCs2AccountSelection => IsCs2Selected && Cs2Accounts.Count > 1 && _selectedCs2Account == null;
    public SteamUserdataAccountCandidate? SelectedCs2Account
    {
        get => _selectedCs2Account;
        set
        {
            if (!SetProperty(ref _selectedCs2Account, value)) return;
            if (value != null)
            {
                _runtime.Settings.Cs2SteamUserdataId = value.UserdataId;
                _runtime.Settings.Cs2SteamUserdataPath = value.DirectoryPath;
                _runtime.SaveSettings(_runtime.Settings);
                AnalyzeCs2IfSelected();
            }
            OnPropertyChanged(nameof(NeedsCs2AccountSelection));
            OnPropertyChanged(nameof(CanEditCs2Config));
        }
    }

    public string Cs2AccountLabel => _localization.T("CS2.Account.Label");
    public string Cs2AccountSelectionMessage => _localization.T("CS2.Account.Multiple");
    public bool CanEditCs2Config => (!IsCs2Selected || !IsCs2Running) && !NeedsCs2AccountSelection && (_cs2Analysis?.UserdataResolution.IsResolved ?? true);
    public string Cs2EditLockMessage => IsCs2Running
        ? Cs2RunningLockText
        : IsCs2Selected && _cs2Analysis != null && !_cs2Analysis.UserdataResolution.IsResolved
            ? _localization.T("CS2.Account.Unresolved")
            : Cs2StoppedEditText;

    public GameOptimizationPreset? SelectedCs2Preset
    {
        get => _selectedCs2Preset;
        set
        {
            if (!SetProperty(ref _selectedCs2Preset, value)) return;
            if (!_suppressCs2PresetRefresh) RefreshCs2Changes();
            OnPropertyChanged(nameof(Cs2PresetDescription));
            OnPropertyChanged(nameof(Cs2AutoexecPath));
        }
    }

    public string Cs2StatusMessage { get => _cs2StatusMessage; set => SetProperty(ref _cs2StatusMessage, value); }
    public string Cs2AutoexecText
    {
        get => _cs2AutoexecText;
        set
        {
            if (SetProperty(ref _cs2AutoexecText, value)) OnPropertyChanged(nameof(IsCs2AutoexecDirty));
        }
    }

    /// <summary>The editor differs from what was last read from or written to disk.</summary>
    public bool IsCs2AutoexecDirty => !string.Equals(_cs2AutoexecText, _savedAutoexecText, StringComparison.Ordinal);

    /// <summary>The last folders of the autoexec path; the full path stays in the tooltip.</summary>
    public string Cs2AutoexecFolderText
    {
        get
        {
            string? path = _cs2Service.GetAutoexecPath(_cs2Analysis);
            string? folder = string.IsNullOrWhiteSpace(path) ? null : Path.GetDirectoryName(path);
            if (folder == null) return Cs2AutoexecPath;
            string[] parts = folder.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            return @"...\" + string.Join('\\', parts.TakeLast(3));
        }
    }

    public string Cs2RadarScale { get => _cs2RadarScale; set => SetProperty(ref _cs2RadarScale, value); }
    public string Cs2AutoexecStatusMessage { get => _cs2AutoexecStatusMessage; set => SetProperty(ref _cs2AutoexecStatusMessage, value); }
    public string SelectedCs2FpsMax { get => _selectedCs2FpsMax; set => SetProperty(ref _selectedCs2FpsMax, value); }
    public string Cs2MouseSensitivity { get => _cs2MouseSensitivity; set => SetProperty(ref _cs2MouseSensitivity, value); }
    public string Cs2Volume { get => _cs2Volume; set => SetProperty(ref _cs2Volume, value); }
    public string Cs2SmokeKey { get => _cs2SmokeKey; set => SetProperty(ref _cs2SmokeKey, value); }
    public string Cs2FlashKey { get => _cs2FlashKey; set => SetProperty(ref _cs2FlashKey, value); }
    public string Cs2MolotovKey { get => _cs2MolotovKey; set => SetProperty(ref _cs2MolotovKey, value); }
    public string Cs2HeKey { get => _cs2HeKey; set => SetProperty(ref _cs2HeKey, value); }
    public string Cs2VoiceKey { get => _cs2VoiceKey; set => SetProperty(ref _cs2VoiceKey, value); }
    public string SelectedCs2JumpBindMode { get => _selectedCs2JumpBindMode; set => SetProperty(ref _selectedCs2JumpBindMode, value); }
    public string Cs2CustomBindKey { get => _cs2CustomBindKey; set => SetProperty(ref _cs2CustomBindKey, value); }
    public string Cs2CustomBindCommandText { get => _cs2CustomBindCommandText; set => SetProperty(ref _cs2CustomBindCommandText, value); }

    public string Cs2ConfigPath => _cs2Analysis?.Paths.VideoConfigPath ?? _localization.T("CS2.NotDetected");
    public string Cs2AutoexecPath => _cs2Service.GetAutoexecPath(_cs2Analysis) ?? _localization.T("CS2.Autoexec.NotDetected");
    public string Cs2ResolutionDisplay => GetCs2DisplayValue(Cs2DisplaySetting.Resolution);
    public string Cs2DisplayModeDisplay => GetCs2DisplayValue(Cs2DisplaySetting.DisplayMode);
    public string Cs2VsyncDisplay => GetCs2DisplayValue(Cs2DisplaySetting.VSync);
    public string Cs2BaselineMatchDisplay => _cs2Analysis == null || _cs2Analysis.BaselineTotalSettings == 0
        ? _localization.T("CS2.NotScannedShort")
        : string.Format(_localization.T("CS2.BaselineMatch"), _cs2Analysis.BaselineMatchedSettings, _cs2Analysis.BaselineTotalSettings);

    private bool IsPolish => _localization.CurrentLanguage == "pl";

    public void RefreshTexts()
    {
        RefreshJumpBindModes();
        foreach (var change in Cs2SettingChanges) change.RefreshTexts();
        OnPropertyChanged(string.Empty);
    }

    public void RefreshProcessState() => RefreshCs2ProcessState();

    public bool ApplyCompetitiveGraphicsPreset()
    {
        if (!EnsureCs2Analysis() || _cs2Analysis is not { Paths.IsComplete: true } analysis)
        {
            Cs2StatusMessage = IsPolish ? "Nie wykryto kompletnej konfiguracji CS2." : "Complete CS2 config was not detected.";
            return false;
        }

        var competitivePreset = FindCompetitivePreset(analysis);
        if (competitivePreset == null)
        {
            Cs2StatusMessage = IsPolish ? "Nie znaleziono Presetu turniejowego." : "Competitive preset was not found.";
            return false;
        }

        PreserveDisplayPreferences(competitivePreset);
        var result = _cs2Service.ApplyPreset(analysis, competitivePreset);
        return CompleteCompetitiveGraphicsApply(result);
    }

    private GameOptimizationPreset? FindCompetitivePreset(Cs2ConfigAnalysis analysis) =>
        analysis.Presets.FirstOrDefault(preset => preset.Id.Equals("cs2_competitive_baseline", StringComparison.OrdinalIgnoreCase));

    private static void PreserveDisplayPreferences(GameOptimizationPreset preset)
    {
        foreach (var change in preset.Changes)
        {
            if (DisplayPreferenceKeys.Contains(change.Key))
            {
                change.IsSelected = false;
                change.TargetValue = change.CurrentValue;
            }
        }
    }

    private bool CompleteCompetitiveGraphicsApply(GameConfigApplyResult result)
    {
        string userMessage = result.Success
            ? string.Format(_localization.T("CS2.Operation.ApplySuccess"), result.AppliedChanges, result.BackupFolder)
            : _localization.T("CS2.Operation.ApplyFailed");
        _runtime.AddActivity(result.Success ? userMessage : userMessage + Environment.NewLine + result.Message, result.Success ? "Info" : "Warn");
        AnalyzeCs2IfSelected();
        Cs2StatusMessage = userMessage;
        return result.Success;
    }

    private void AnalyzeCs2IfSelected()
    {
        AnalyzeCs2IfSelected(customTargets: null);
    }

    private void AnalyzeCs2IfSelected(IReadOnlyDictionary<string, string>? customTargets)
    {
        ResetAnalysisPresentation();

        if (!CanAnalyzeSelectedItem())
        {
            NotifyCs2OverviewChanged();
            return;
        }

        var analysis = _cs2Service.Analyze(
            SelectedLibraryItem!.Item,
            _runtime.Settings.Cs2SteamUserdataId,
            _runtime.Settings.Cs2SteamUserdataPath);
        _cs2Analysis = analysis;
        RefreshResolvedAccounts(analysis);
        UpdateAnalysisStatus(analysis);
        AddLocalizedPresets(analysis);

        if (customTargets != null)
        {
            SelectCustomCs2PresetFromCurrentSettings(customTargets);
        }

        SelectedCs2Preset ??= Cs2Presets.FirstOrDefault(preset => preset.Id.Equals("cs2_competitive_baseline", StringComparison.OrdinalIgnoreCase))
            ?? Cs2Presets.FirstOrDefault();

        LoadCs2Autoexec(Cs2AutoexecLoadMode.ReadExisting);
        NotifyCs2OverviewChanged();
    }

    private void ResetAnalysisPresentation()
    {
        Cs2Presets.Clear();
        Cs2SettingChanges.Clear();
        _cs2Analysis = null;
        SelectedCs2Preset = null;
        Cs2StatusMessage = string.Empty;
        Cs2AutoexecText = string.Empty;
        MarkAutoexecSaved();
        Cs2AutoexecStatusMessage = string.Empty;
    }

    private bool CanAnalyzeSelectedItem()
    {
        if (!IsCs2Selected || SelectedLibraryItem == null) return false;

        RefreshCs2ProcessState();
        if (!IsCs2Running) return true;

        Cs2StatusMessage = IsPolish
            ? "CS2 jest uruchomiony. FrameHub nie odczytuje teraz żadnych wartości z plików konfiguracyjnych. Zamknij grę, aby wczytać lub edytować Config."
            : "CS2 is running. FrameHub is not reading any values from CS2 config files right now. Close the game to load or edit Config.";
        Cs2AutoexecStatusMessage = Cs2StatusMessage;
        _runtime.AddActivity(Cs2StatusMessage, "Warn");
        return false;
    }

    private void RefreshResolvedAccounts(Cs2ConfigAnalysis analysis)
    {
        Cs2Accounts.Clear();
        foreach (var account in analysis.UserdataResolution.Candidates) Cs2Accounts.Add(account);
        _selectedCs2Account = analysis.UserdataResolution.Selected;
        OnPropertyChanged(nameof(SelectedCs2Account));
        OnPropertyChanged(nameof(NeedsCs2AccountSelection));
        OnPropertyChanged(nameof(CanEditCs2Config));
        OnPropertyChanged(nameof(Cs2EditLockMessage));
    }

    private void UpdateAnalysisStatus(Cs2ConfigAnalysis analysis)
    {
        Cs2StatusMessage = !analysis.UserdataResolution.IsResolved
            ? (analysis.UserdataResolution.Candidates.Count > 1
                ? _localization.T("CS2.Account.Multiple")
                : _localization.T("CS2.Account.None"))
            // A found config needs no message: its path is already on screen.
            : (analysis.Paths.IsComplete ? string.Empty : _localization.T("CS2.NotDetected"));
    }

    private void AddLocalizedPresets(Cs2ConfigAnalysis analysis)
    {
        foreach (var preset in analysis.Presets)
        {
            string localizedName = _localization.T($"CS2.Preset.{preset.Id}.Name");
            if (!localizedName.StartsWith("CS2.Preset.", StringComparison.OrdinalIgnoreCase)) preset.DisplayName = localizedName;
            Cs2Presets.Add(preset);
        }
    }

    private void RefreshCs2Changes()
    {
        Cs2SettingChanges.Clear();
        OnPropertyChanged(nameof(ApplyCs2SelectionText));
        if (SelectedCs2Preset == null) return;

        foreach (var change in SelectedCs2Preset.Changes)
        {
            var vm = new Cs2SettingChangeViewModel(change, _localization);
            vm.TargetValueChangedByUser += (_, _) => MarkCs2PresetAsCustom();
            vm.PropertyChanged += OnCs2SettingPropertyChanged;
            Cs2SettingChanges.Add(vm);
        }
        OnPropertyChanged(nameof(ApplyCs2SelectionText));
    }

    private void OnCs2SettingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(Cs2SettingChangeViewModel.IsSelected)) OnPropertyChanged(nameof(ApplyCs2SelectionText));
    }

    private void MarkCs2PresetAsCustom()
    {
        if (SelectedCs2Preset?.Id.Equals("cs2_custom", StringComparison.OrdinalIgnoreCase) == true) return;
        if (Cs2SettingChanges.Count == 0) return;

        var custom = new GameOptimizationPreset
        {
            Id = "cs2_custom",
            DisplayName = IsPolish ? "Niestandardowy" : "Custom",
            Description = IsPolish
                ? "Niestandardowy zestaw ustawień utworzony przez ręczną zmianę wartości w kolumnie Ustaw."
                : "Custom settings created by manually changing values in the Set column.",
            Changes = Cs2SettingChanges.Select(vm => vm.Change).ToList()
        };

        var existing = Cs2Presets.FirstOrDefault(preset => preset.Id.Equals("cs2_custom", StringComparison.OrdinalIgnoreCase));
        if (existing != null) Cs2Presets.Remove(existing);
        Cs2Presets.Add(custom);

        _suppressCs2PresetRefresh = true;
        try
        {
            SelectedCs2Preset = custom;
        }
        finally
        {
            _suppressCs2PresetRefresh = false;
        }

        OnPropertyChanged(nameof(Cs2PresetDescription));
    }

    private void SelectCustomCs2PresetFromCurrentSettings(IReadOnlyDictionary<string, string> customTargets)
    {
        if (_cs2Analysis == null) return;

        var baseline = _cs2Analysis.Presets.FirstOrDefault(preset => preset.Id.Equals("cs2_competitive_baseline", StringComparison.OrdinalIgnoreCase));
        if (baseline == null) return;

        var custom = new GameOptimizationPreset
        {
            Id = "cs2_custom",
            DisplayName = IsPolish ? "Niestandardowy" : "Custom",
            Description = IsPolish
                ? "Niestandardowy zestaw ustawień utworzony przez ręczną zmianę wartości w kolumnie Ustaw."
                : "Custom settings created by manually changing values in the Set column.",
            Changes = baseline.Changes.Select(change => CloneCs2ChangeForCustomPreset(change, customTargets)).ToList()
        };

        var existing = Cs2Presets.FirstOrDefault(preset => preset.Id.Equals("cs2_custom", StringComparison.OrdinalIgnoreCase));
        if (existing != null) Cs2Presets.Remove(existing);
        Cs2Presets.Add(custom);

        _suppressCs2PresetRefresh = true;
        try
        {
            SelectedCs2Preset = custom;
        }
        finally
        {
            _suppressCs2PresetRefresh = false;
        }

        RefreshCs2Changes();
        OnPropertyChanged(nameof(Cs2PresetDescription));
    }

    private static GameSettingChange CloneCs2ChangeForCustomPreset(GameSettingChange source, IReadOnlyDictionary<string, string> customTargets)
    {
        var clone = new GameSettingChange
        {
            Key = source.Key,
            DisplayName = source.DisplayName,
            Description = source.Description,
            CurrentValue = source.CurrentValue,
            RecommendedValue = source.RecommendedValue,
            TargetValue = ResolveCustomTarget(source, customTargets),
            TargetFile = source.TargetFile,
            RiskLevel = source.RiskLevel,
            IsOptional = source.IsOptional,
            CanApply = source.CanApply,
            Options = CloneOptions(source.Options)
        };

        SetCustomPresetStatus(clone);
        return clone;
    }

    private static string ResolveCustomTarget(GameSettingChange source, IReadOnlyDictionary<string, string> customTargets)
    {
        if (!customTargets.TryGetValue(source.Key, out string? target)) return source.CurrentValue;
        return string.IsNullOrWhiteSpace(target) ? source.CurrentValue : target;
    }

    private static List<GameSettingOption> CloneOptions(IEnumerable<GameSettingOption> options) =>
        options.Select(option => new GameSettingOption
        {
            Value = option.Value,
            DisplayOverride = option.DisplayOverride
        }).ToList();

    private static void SetCustomPresetStatus(GameSettingChange clone)
    {
        clone.IsSelected = false;
        if (string.Equals(clone.CurrentValue, "not found", StringComparison.OrdinalIgnoreCase))
        {
            clone.Status = GameOptimizationSettingStatus.NotDetected;
        }
        else if (!clone.CanApply)
        {
            clone.Status = GameOptimizationSettingStatus.ReadOnly;
        }
        else if (clone.IsOptional && !string.Equals(clone.CurrentValue, clone.RecommendedValue, StringComparison.OrdinalIgnoreCase))
        {
            clone.Status = GameOptimizationSettingStatus.OptionalPreference;
        }
        else
        {
            clone.Status = string.Equals(clone.CurrentValue, clone.RecommendedValue, StringComparison.OrdinalIgnoreCase)
                ? GameOptimizationSettingStatus.MatchesBaseline
                : GameOptimizationSettingStatus.DifferentFromBaseline;
        }
    }

    private string GetCs2DisplayValue(Cs2DisplaySetting setting)
    {
        string key = setting switch
        {
            Cs2DisplaySetting.Resolution => "cs2.resolution",
            Cs2DisplaySetting.DisplayMode => "cs2.display_mode",
            Cs2DisplaySetting.VSync => "setting.mat_vsync",
            _ => throw new ArgumentOutOfRangeException(nameof(setting), setting, null)
        };
        var preset = SelectedCs2Preset ?? Cs2Presets.FirstOrDefault();
        var change = preset?.Changes.FirstOrDefault(x => x.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        return change == null ? _localization.T("CS2.NotScannedShort") : new Cs2SettingChangeViewModel(change, _localization).CurrentDisplayValue;
    }

    private void NotifyCs2OverviewChanged()
    {
        OnPropertyChanged(nameof(Cs2ConfigPath));
        OnPropertyChanged(nameof(Cs2ResolutionDisplay));
        OnPropertyChanged(nameof(Cs2DisplayModeDisplay));
        OnPropertyChanged(nameof(Cs2VsyncDisplay));
        OnPropertyChanged(nameof(Cs2BaselineMatchDisplay));
        OnPropertyChanged(nameof(Cs2PresetDescription));
        OnPropertyChanged(nameof(Cs2AutoexecPath));
        OnPropertyChanged(nameof(Cs2AutoexecFolderText));
    }

    private bool EnsureCs2Analysis()
    {
        if (_cs2Analysis != null) return true;
        if (!IsCs2Selected || SelectedLibraryItem == null) return false;

        RefreshCs2ProcessState();
        if (IsCs2Running)
        {
            Cs2StatusMessage = IsPolish
                ? "CS2 jest uruchomiony. FrameHub nie odczytuje teraz żadnych wartości z plików konfiguracyjnych."
                : "CS2 is running. FrameHub is not reading any values from CS2 config files right now.";
            Cs2AutoexecStatusMessage = Cs2StatusMessage;
            _runtime.AddActivity(Cs2StatusMessage, "Warn");
            return false;
        }

        _cs2Analysis = _cs2Service.Analyze(SelectedLibraryItem.Item);
        return true;
    }

    private void RefreshCs2ProcessState()
    {
        IsCs2Running = IsCs2ProcessRunning();
    }

    private static bool IsCs2ProcessRunning()
    {
        var processes = Process.GetProcessesByName("cs2");
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private bool EnsureCs2CanRead(Cs2ConfigOperation operation)
    {
        RefreshCs2ProcessState();
        if (!IsCs2Running) return true;

        string actionName = GetOperationName(operation);
        string message = IsPolish
            ? $"Nie wykonano operacji '{actionName}', bo CS2 jest uruchomiony. FrameHub nie odczytuje żadnych wartości z plików konfiguracyjnych podczas działania gry."
            : $"Skipped '{actionName}' because CS2 is running. FrameHub does not read any CS2 config values while the game is running.";
        Cs2StatusMessage = message;
        Cs2AutoexecStatusMessage = message;
        _runtime.AddActivity(message, "Warn");
        return false;
    }

    private bool EnsureCs2CanEdit(Cs2ConfigOperation operation)
    {
        RefreshCs2ProcessState();
        if (!IsCs2Running) return true;

        string actionName = GetOperationName(operation);
        string message = IsPolish
            ? $"Nie wykonano operacji '{actionName}', bo CS2 jest uruchomiony. Zamknij grę i spróbuj ponownie."
            : $"Skipped '{actionName}' because CS2 is running. Close the game and try again.";
        Cs2StatusMessage = message;
        Cs2AutoexecStatusMessage = message;
        _runtime.AddActivity(message, "Warn");
        return false;
    }

    private static string GetOperationName(Cs2ConfigOperation operation) =>
        OperationNames.TryGetValue(operation, out string? name)
            ? name
            : throw new ArgumentOutOfRangeException(nameof(operation), operation, null);

    private void LoadCs2Autoexec(Cs2AutoexecLoadMode loadMode)
    {
        if (!EnsureCs2CanRead(Cs2ConfigOperation.LoadAutoexec)) return;
        if (!EnsureCs2Analysis() || _cs2Analysis == null) return;
        var result = _cs2Service.LoadAutoexec(_cs2Analysis, loadMode == Cs2AutoexecLoadMode.CreateIfMissing);
        if (result.Success)
        {
            Cs2AutoexecText = result.Content;
            MarkAutoexecSaved();
        }
        Cs2AutoexecStatusMessage = result.Success
            ? string.Format(_localization.T("CS2.Operation.AutoexecLoaded"), result.Path)
            : _localization.T("CS2.Operation.AutoexecLoadFailed");
        OnPropertyChanged(nameof(Cs2AutoexecPath));
    }

    private void SaveCs2Autoexec()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.SaveAutoexec)) return;
        if (!EnsureCs2Analysis() || _cs2Analysis == null) return;
        var result = _cs2Service.SaveAutoexec(_cs2Analysis, Cs2AutoexecText);
        if (result.Success) MarkAutoexecSaved();
        Cs2AutoexecStatusMessage = result.Success
            ? string.Format(_localization.T("CS2.Operation.AutoexecSaved"), _cs2Service.GetAutoexecPath(_cs2Analysis))
            : _localization.T("CS2.Operation.AutoexecSaveFailed");
        _runtime.AddActivity(result.Success ? Cs2AutoexecStatusMessage : Cs2AutoexecStatusMessage + Environment.NewLine + result.Message, result.Success ? "Info" : "Warn");
        OnPropertyChanged(nameof(Cs2AutoexecPath));
    }

    private void MarkAutoexecSaved()
    {
        _savedAutoexecText = _cs2AutoexecText;
        OnPropertyChanged(nameof(IsCs2AutoexecDirty));
    }

    private void OpenCs2AutoexecFolder()
    {
        if (!EnsureCs2Analysis() || _cs2Analysis == null) return;
        string? path = _cs2Service.GetAutoexecPath(_cs2Analysis);
        string? folder = string.IsNullOrWhiteSpace(path) ? null : Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(folder) && Directory.Exists(folder))
        {
            Process.Start(new ProcessStartInfo { FileName = folder, UseShellExecute = true });
        }
    }

    private void ClearCs2Autoexec()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.ClearAutoexecEditor)) return;
        Cs2AutoexecText = string.Empty;
        Cs2AutoexecStatusMessage = IsPolish ? "Wyczyszczono edytor. Kliknij Zapisz autoexec.cfg, aby zapisać pusty plik." : "Editor cleared. Click Save autoexec.cfg to write an empty file.";
    }

    private void InsertCs2RadarSettings()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.InsertRadarSettings)) return;
        string scale = SanitizeValue(Cs2RadarScale, RadarScaleFallback);
        UpsertFrameHubCommand("radar", Cs2AutoexecCategory.Qol, new[]
        {
            $"cl_radar_scale \"{scale}\"",
            "cl_radar_always_centered \"0\""
        });
    }

    private void InsertCs2Console()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.InsertConsoleSetting)) return;
        UpsertFrameHubCommand("console", Cs2AutoexecCategory.Qol, new[] { "con_enable \"1\"" });
    }

    private void InsertCs2FpsMax()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.InsertFpsMax)) return;
        string value = SanitizeValue(SelectedCs2FpsMax, FpsMaxPlaceholder);
        UpsertFrameHubCommand("fps_max", Cs2AutoexecCategory.General, new[] { $"fps_max \"{value}\"" });
    }

    private void InsertCs2Sensitivity()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.InsertSensitivity)) return;
        string value = SanitizeValue(Cs2MouseSensitivity, MouseSensitivityPlaceholder);
        UpsertFrameHubCommand("sensitivity", Cs2AutoexecCategory.General, new[] { $"sensitivity \"{value}\"" });
    }

    private void InsertCs2Volume()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.InsertVolume)) return;
        string value = SanitizeValue(Cs2Volume, VolumePlaceholder);
        UpsertFrameHubCommand("volume", Cs2AutoexecCategory.General, new[] { $"volume \"{value}\"" });
    }

    private void InsertCs2Bind(string key, Cs2ConfigOperation operation)
    {
        if (!EnsureCs2CanEdit(operation)) return;
        var (fallbackKey, command, blockKey) = GetBindDefinition(operation);
        key = SanitizeKey(SanitizeValue(key, fallbackKey));
        if (string.IsNullOrWhiteSpace(key)) return;
        UpsertFrameHubCommand($"bind_{blockKey}", Cs2AutoexecCategory.Binds, new[] { $"bind \"{key}\" \"{command}\"" });
    }

    private static (string FallbackKey, string Command, string BlockKey) GetBindDefinition(Cs2ConfigOperation operation) =>
        operation switch
        {
            Cs2ConfigOperation.InsertSmokeBind => (SmokeKeyFallback, "slot8", "smoke"),
            Cs2ConfigOperation.InsertFlashBind => (FlashKeyFallback, "slot7", "flash"),
            Cs2ConfigOperation.InsertMolotovBind => (MolotovKeyFallback, "slot10", "molotov"),
            Cs2ConfigOperation.InsertHeBind => (HeKeyFallback, "slot6", "he"),
            Cs2ConfigOperation.InsertVoiceBind => (VoiceKeyFallback, "+voicerecord", "voice"),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation, null)
        };

    private void RefreshJumpBindModes()
    {
        int selectedIndex = Math.Max(0, Cs2JumpBindModes.IndexOf(SelectedCs2JumpBindMode));
        string[] labels = IsPolish ? ["Oba", "Scroll w dół", "Scroll w górę"] : ["Both", "Scroll down", "Scroll up"];
        Cs2JumpBindModes.Clear();
        foreach (string label in labels) Cs2JumpBindModes.Add(label);
        SelectedCs2JumpBindMode = labels[Math.Min(selectedIndex, labels.Length - 1)];
    }
    private void InsertCs2JumpBind()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.InsertJumpBind)) return;
        var lines = new List<string>();
        if (IncludesScrollDown())
        {
            lines.Add("bind \"mwheeldown\" \"+jump\"");
        }
        if (IncludesScrollUp())
        {
            lines.Add("bind \"mwheelup\" \"+jump\"");
        }
        if (lines.Count > 0) UpsertFrameHubCommand("bind_jump_scroll", Cs2AutoexecCategory.Binds, lines);
    }

    private bool IncludesScrollDown()
    {
        string mode = SelectedCs2JumpBindMode ?? string.Empty;
        return mode.Contains("dół", StringComparison.OrdinalIgnoreCase)
            || mode.Contains("down", StringComparison.OrdinalIgnoreCase)
            || IsBothScrollMode();
    }

    private bool IncludesScrollUp()
    {
        string mode = SelectedCs2JumpBindMode ?? string.Empty;
        return mode.Contains("gór", StringComparison.OrdinalIgnoreCase)
            || mode.Contains("up", StringComparison.OrdinalIgnoreCase)
            || IsBothScrollMode();
    }

    private bool IsBothScrollMode()
    {
        string mode = SelectedCs2JumpBindMode ?? string.Empty;
        return mode.Equals("Oba", StringComparison.OrdinalIgnoreCase)
            || mode.Equals("Both", StringComparison.OrdinalIgnoreCase);
    }

    private void InsertCs2CustomBind()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.InsertCustomBind)) return;
        string key = SanitizeKey(Cs2CustomBindKey);
        string command = (Cs2CustomBindCommandText ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(command)) return;
        command = command.Replace("\"", "");
        UpsertFrameHubCommand($"bind_custom_{key.ToLowerInvariant()}", Cs2AutoexecCategory.CustomBinds, new[] { $"bind \"{key}\" \"{command}\"" });
    }

    private void UpsertFrameHubCommand(string commandKey, Cs2AutoexecCategory category, IEnumerable<string> commandLines)
    {
        const string startMarker = "// >>> FrameHub: CS2 generated config";
        const string endMarker = "// <<< FrameHub: CS2 generated config";
        string current = Cs2AutoexecText ?? string.Empty;
        string pattern = Regex.Escape(startMarker) + "(?<body>.*?)" + Regex.Escape(endMarker);
        string keyTag = $"// FrameHubKey:{commandKey}";
        string body;

        var match = Regex.Match(current, pattern, RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (match.Success)
        {
            body = match.Groups["body"].Value.Trim('\r', '\n');
        }
        else
        {
            body = "// General" + Environment.NewLine + "// QOL" + Environment.NewLine + "// Binds" + Environment.NewLine + "// Custom binds";
        }

        var lines = body.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)
            .Where(line => !line.Contains($"FrameHubKey:{commandKey}", StringComparison.OrdinalIgnoreCase))
            .ToList();

        string categoryHeader = GetCategoryHeader(category);
        int categoryIndex = lines.FindIndex(line => line.Trim().Equals(categoryHeader, StringComparison.OrdinalIgnoreCase));
        if (categoryIndex < 0)
        {
            lines.Add(categoryHeader);
            categoryIndex = lines.Count - 1;
        }

        int insertAt = categoryIndex + 1;
        while (insertAt < lines.Count && !lines[insertAt].TrimStart().StartsWith("// ", StringComparison.Ordinal)) insertAt++;
        var tagged = commandLines.Select(line => line.Trim() + " " + keyTag).Where(line => !string.IsNullOrWhiteSpace(line)).ToList();
        lines.InsertRange(insertAt, tagged);

        string newBlock = startMarker + Environment.NewLine + string.Join(Environment.NewLine, lines).Trim() + Environment.NewLine + endMarker;
        if (match.Success)
        {
            Cs2AutoexecText = Regex.Replace(current, pattern, newBlock, RegexOptions.Singleline | RegexOptions.IgnoreCase);
        }
        else
        {
            string separator = string.IsNullOrWhiteSpace(current) ? string.Empty : Environment.NewLine + Environment.NewLine;
            Cs2AutoexecText = current.TrimEnd() + separator + newBlock + Environment.NewLine;
        }
        Cs2AutoexecStatusMessage = _localization.T("CS2.Autoexec.SnippetAdded");
    }

    private static string GetCategoryHeader(Cs2AutoexecCategory category) =>
        category switch
        {
            Cs2AutoexecCategory.General => "// General",
            Cs2AutoexecCategory.Qol => "// QOL",
            Cs2AutoexecCategory.Binds => "// Binds",
            Cs2AutoexecCategory.CustomBinds => "// Custom binds",
            _ => throw new ArgumentOutOfRangeException(nameof(category), category, null)
        };

    private static string SanitizeValue(string? value, string fallback)
    {
        value = (value ?? string.Empty).Trim().Replace("\"", "");
        return string.IsNullOrWhiteSpace(value) ? fallback : value;
    }

    private static string SanitizeKey(string? key)
    {
        return (key ?? string.Empty).Trim().Replace("\"", "");
    }

    private void BackupCs2()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.BackupConfig)) return;
        if (_cs2Analysis == null) return;
        var result = _cs2Service.CreateBackup(_cs2Analysis);
        string userMessage = result.Success
            ? string.Format(_localization.T("CS2.Operation.BackupSuccess"), result.BackupFolder)
            : _localization.T("CS2.Operation.BackupFailed");
        _runtime.AddActivity(result.Success ? userMessage : userMessage + Environment.NewLine + result.Message, result.Success ? "Info" : "Warn");
        if (result.Success)
        {
            AnalyzeCs2IfSelected();
        }
        Cs2StatusMessage = userMessage;
    }

    private void ApplyCs2Preset()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.ApplyGraphicsPreset)) return;
        if (_cs2Analysis == null || SelectedCs2Preset == null) return;

        var analysis = _cs2Analysis;
        var selectedPreset = SelectedCs2Preset;
        bool wasCustomPreset = selectedPreset.Id.Equals("cs2_custom", StringComparison.OrdinalIgnoreCase);
        var customTargets = CaptureCustomPresetTargets();
        SynchronizeSelectedPresetChanges();
        var result = _cs2Service.ApplyPreset(analysis, selectedPreset);
        string userMessage = BuildPresetApplyMessage(result);
        _runtime.AddActivity(userMessage, result.Success ? "Info" : "Warn");
        if (result.Success && wasCustomPreset)
            AnalyzeCs2IfSelected(customTargets);
        else
            AnalyzeCs2IfSelected();
        Cs2StatusMessage = userMessage;
    }

    private Dictionary<string, string> CaptureCustomPresetTargets() =>
        Cs2SettingChanges.ToDictionary(
            vm => vm.Change.Key,
            vm => string.IsNullOrWhiteSpace(vm.Change.TargetValue) ? vm.Change.RecommendedValue : vm.Change.TargetValue,
            StringComparer.OrdinalIgnoreCase);

    private void SynchronizeSelectedPresetChanges()
    {
        foreach (var viewModel in Cs2SettingChanges) viewModel.Change.IsSelected = viewModel.IsSelected;
    }

    private string BuildPresetApplyMessage(GameConfigApplyResult result)
    {
        if (!result.Success) return _localization.T("CS2.Operation.ApplyFailed") + Environment.NewLine + result.Message;
        if (result.AppliedChanges == 0)
        {
            return IsPolish
                ? "Wybrane wartości są już ustawione. Nie zmieniono plików ani nie utworzono nowej kopii."
                : "The selected values are already set. No files were changed and no new backup was created.";
        }

        return string.Format(_localization.T("CS2.Operation.ApplySuccess"), result.AppliedChanges, result.BackupFolder);
    }

    private void RestoreLatestCs2Backup()
    {
        if (!EnsureCs2CanEdit(Cs2ConfigOperation.RestoreBackup)) return;
        if (_cs2Analysis == null) AnalyzeCs2IfSelected();
        if (_cs2Analysis == null) return;
        if (!ConfirmRestoreLatestBackup()) return;

        var result = _cs2Service.RestoreLatestBackup(_cs2Analysis);
        if (result.Success) AnalyzeCs2IfSelected();
        Cs2StatusMessage = result.Success
            ? _localization.T("CS2.Operation.RestoreSuccess")
            : _localization.T("CS2.Operation.RestoreFailed") + Environment.NewLine + result.Message;
        _runtime.AddActivity(Cs2StatusMessage, result.Success ? "Info" : "Warn");
    }

    private bool ConfirmRestoreLatestBackup() =>
        ModernDialogService.ShowWarningConfirm(
            System.Windows.Application.Current?.MainWindow,
            new ConfirmationDialogText(
                RestoreCs2Text,
                IsPolish ? "Przywrócić ostatnią kopię konfiguracji dla wybranego konta? Zastąpi to bieżące pliki. Pliki nieobecne w kopii zostaną usunięte."
                    : "Restore the latest configuration snapshot for the selected account? This replaces current files. Files recorded as absent will be removed.",
                RestoreCs2Text,
                _localization.T("Dialog.Cancel")));

    private void OnCs2ProcessTimerTick(object? sender, EventArgs e) => RefreshCs2ProcessState();

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _cs2ProcessTimer.Stop();
        _cs2ProcessTimer.Tick -= OnCs2ProcessTimerTick;
    }
}
