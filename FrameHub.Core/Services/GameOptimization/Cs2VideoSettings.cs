using System;
using System.Collections.Generic;
using System.Linq;
using FrameHub.Core.Models.GameOptimization;

namespace FrameHub.Core.Services.GameOptimization;

/// <summary>
/// Translation between CS2's video and convar keys and the settings FrameHub shows and writes.
/// Pure: files, backups and arbitration stay in <see cref="Cs2OptimizationService"/>.
/// </summary>
internal static class Cs2VideoSettings
{
    public const string ResolutionKey = "cs2.resolution";
    public const string DisplayModeKey = "cs2.display_mode";
    public const string MsaaKey = "cs2.msaa_mode";
    private const string NotFound = "not found";

    /// <summary>One setting: its key, the competitive value and the values that may be written.</summary>
    private sealed record Definition(
        string Key,
        string Competitive,
        string[] Options,
        GameOptimizationTargetFile File = GameOptimizationTargetFile.VideoConfig,
        bool IsPreference = false);

    private static readonly string[] OnOff = ["0", "1"];
    private static readonly string[] Quality = ["0", "1", "2", "3"];

    private static readonly Dictionary<string, string> ResolutionLabels = new()
    {
        ["1920x1080|1"] = "1920x1080 (16:9)",
        ["1440x1080|0"] = "1440x1080 (4:3)",
        ["1280x960|0"] = "1280x960 (4:3)",
        ["1680x1050|2"] = "1680x1050 (16:10)",
        ["1024x768|0"] = "1024x768 (4:3)",
        ["1280x1024|0"] = "1280x1024 (5:4; CS2 shows 4:3)"
    };

    private static readonly string[] DisplayModeKeys =
        ["setting.fullscreen", "setting.coop_fullscreen", "setting.nowindowborder", "setting.fullscreen_min_on_focus_loss"];

    // Values in the order of DisplayModeKeys.
    private static readonly (string Mode, string[] Values)[] DisplayModes =
    [
        ("fullscreen", ["1", "0", "0", "1"]),
        ("borderless", ["0", "1", "1", "0"]),
        ("windowed", ["0", "0", "0", "0"])
    ];

    private static readonly (string Mode, string Samples, string Cmaa)[] MsaaModes =
    [
        ("none", "0", "0"),
        ("cmaa2", "0", "1"),
        ("2x", "2", "0"),
        ("4x", "4", "0"),
        ("8x", "8", "0")
    ];

    private static readonly Definition[] Definitions =
    [
        new(ResolutionKey, "1280x960|0", [.. ResolutionLabels.Keys], IsPreference: true),
        new(DisplayModeKey, "fullscreen", [.. DisplayModes.Select(x => x.Mode)], IsPreference: true),
        new("r_player_visibility_mode", "1", OnOff, GameOptimizationTargetFile.MachineConvars),
        new("setting.mat_vsync", "0", OnOff),
        new("setting.r_low_latency", "1", OnOff),
        new(MsaaKey, "2x", [.. MsaaModes.Select(x => x.Mode)]),
        new("setting.videocfg_shadow_quality", "0", Quality),
        new("setting.videocfg_dynamic_shadows", "1", OnOff),
        new("setting.videocfg_texture_detail", "0", Quality),
        new("setting.r_texturefilteringquality", "2", ["0", "1", "2", "3", "4", "5"]),
        new("setting.shaderquality", "0", Quality),
        new("setting.videocfg_particle_detail", "0", Quality),
        new("setting.videocfg_ao_detail", "0", ["0", "1", "2"]),
        new("setting.videocfg_hdr_detail", "-1", ["0", "-1", "1"]),
        new("setting.videocfg_fsr_detail", "0", ["4", "3", "2", "1", "0"])
    ];

    public static string Summarize(IReadOnlyDictionary<string, string> video)
    {
        if (video.Count == 0) return "Nie wykryto ustawień obrazu.";
        string res = ReadResolution(video);
        string displayMode = ReadDisplayMode(video);
        string vsync = Get(video, "setting.mat_vsync", "?") == "0" ? "off" : "on";
        string latency = Get(video, "setting.r_low_latency", "?") == "1" ? "on" : "off/unknown";
        return $"{res}; display={displayMode}; v-sync={vsync}; low-latency={latency}";
    }

    public static GameOptimizationPreset CompetitivePreset(
        IReadOnlyDictionary<string, string> video,
        IReadOnlyDictionary<string, string> machine)
    {
        List<GameSettingChange> changes = Definitions
            .Select(definition => Compare(definition, Current(definition, video, machine), definition.Competitive))
            .ToList();

        // Resolution and display mode stay the player's choice.
        foreach (GameSettingChange change in changes.Where(change => change.Key is ResolutionKey or DisplayModeKey))
        {
            change.IsSelected = false;
            change.TargetValue = change.CurrentValue;
        }

        return new GameOptimizationPreset
        {
            Id = "cs2_competitive_baseline",
            DisplayName = "Preset turniejowy",
            Description = "Preset turniejowy FrameHub oparty na dostarczonych ustawieniach CS2. Nie zmienia rozdzielczości ani trybu wyświetlania — te ustawienia zostają preferencją użytkownika.",
            Changes = changes
        };
    }

    public static GameOptimizationPreset BackupPreset(
        IReadOnlyDictionary<string, string> video,
        IReadOnlyDictionary<string, string> machine,
        IReadOnlyDictionary<string, string> backupVideo,
        IReadOnlyDictionary<string, string> backupMachine)
    {
        List<GameSettingChange> changes = Definitions
            .Select(definition => CompareWithBackup(
                definition, Current(definition, video, machine), Current(definition, backupVideo, backupMachine)))
            .ToList();

        return new GameOptimizationPreset
        {
            Id = "cs2_latest_backup",
            DisplayName = "Kopia zapasowa",
            Description = "Preset wczytany z ostatniej kopii zapasowej CS2 w FrameHub. Użyj go do porównania albo przywrócenia pojedynczych wartości. Osobny przycisk przywracania nadal jest najbezpieczniejszą pełną drogą cofnięcia zmian.",
            Changes = changes
        };
    }

    /// <summary>Nothing is preselected; a setting absent from the backup keeps its current value.</summary>
    private static GameSettingChange CompareWithBackup(Definition definition, string current, string stored)
    {
        GameSettingChange change = Compare(definition, current, stored == NotFound ? current : stored);
        change.IsSelected = false;

        // A custom value the player had (such as their own resolution) must stay restorable.
        if (stored != NotFound && change.Options.All(option => option.Value != stored))
        {
            change.Options.Add(Option(stored));
        }

        return change;
    }

    /// <summary>The config keys and values that write <paramref name="mode"/>; anything unknown is windowed.</summary>
    public static void WriteDisplayMode(string mode, IDictionary<string, string> replacements)
    {
        string[] values = DisplayModes
            .FirstOrDefault(x => x.Mode.Equals(mode, StringComparison.OrdinalIgnoreCase)).Values ?? DisplayModes[^1].Values;
        for (int i = 0; i < DisplayModeKeys.Length; i++) replacements[DisplayModeKeys[i]] = values[i];
    }

    /// <summary>Writes nothing for an unknown mode, which the caller rejects.</summary>
    public static void WriteMsaaMode(string mode, IDictionary<string, string> replacements)
    {
        foreach (var (name, samples, cmaa) in MsaaModes)
        {
            if (!name.Equals(mode, StringComparison.OrdinalIgnoreCase)) continue;
            replacements["setting.msaa_samples"] = samples;
            replacements["setting.r_csgo_cmaa_enable"] = cmaa;
        }
    }

    public static void WriteResolution(string value, IDictionary<string, string> replacements)
    {
        string[] parts = value.Split('|');
        string[] size = parts[0].Split('x', 'X');
        if (size.Length == 2)
        {
            replacements["setting.defaultres"] = size[0];
            replacements["setting.defaultresheight"] = size[1];
        }

        if (parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]))
        {
            replacements["setting.aspectratiomode"] = parts[1];
        }
    }

    private static string Current(
        Definition definition,
        IReadOnlyDictionary<string, string> video,
        IReadOnlyDictionary<string, string> machine) => definition.Key switch
    {
        ResolutionKey => ReadResolution(video) is var size && size == NotFound
            ? NotFound
            : size + "|" + Get(video, "setting.aspectratiomode", "0"),
        DisplayModeKey => ReadDisplayMode(video),
        MsaaKey => ReadMsaaMode(video),
        _ => Get(definition.File == GameOptimizationTargetFile.MachineConvars ? machine : video, definition.Key, NotFound)
    };

    private static GameSettingChange Compare(Definition definition, string current, string recommended)
    {
        var change = new GameSettingChange
        {
            Key = definition.Key,
            DisplayName = definition.Key,
            Description = string.Empty,
            CurrentValue = current,
            RecommendedValue = recommended,
            TargetValue = recommended,
            TargetFile = definition.File,
            Options = definition.Options.Select(Option).ToList(),
            CanApply = true,
            IsSelected = false,
            IsOptional = definition.IsPreference,
            RiskLevel = definition.IsPreference ? GameOptimizationRiskLevel.Preference : GameOptimizationRiskLevel.Safe
        };
        UpdateStatus(change);
        return change;
    }

    private static GameSettingOption Option(string value) =>
        new() { Value = value, DisplayOverride = ResolutionLabels.GetValueOrDefault(value) };

    private static void UpdateStatus(GameSettingChange change)
    {
        if (string.Equals(change.CurrentValue, NotFound, StringComparison.OrdinalIgnoreCase))
        {
            change.Status = GameOptimizationSettingStatus.NotDetected;
            return;
        }

        bool matches = string.Equals(change.CurrentValue, change.RecommendedValue, StringComparison.OrdinalIgnoreCase);
        change.IsSelected = !matches;
        change.Status = matches
            ? GameOptimizationSettingStatus.MatchesBaseline
            : change.IsOptional
                ? GameOptimizationSettingStatus.OptionalPreference
                : GameOptimizationSettingStatus.DifferentFromBaseline;
    }

    private static string ReadResolution(IReadOnlyDictionary<string, string> video)
    {
        string width = Get(video, "setting.defaultres", "?");
        string height = Get(video, "setting.defaultresheight", "?");
        return width == "?" || height == "?" ? NotFound : $"{width}x{height}";
    }

    private static string ReadDisplayMode(IReadOnlyDictionary<string, string> video)
    {
        string[] values = DisplayModeKeys.Select(key => Get(video, key, "?")).ToArray();
        return DisplayModes.FirstOrDefault(x => x.Values.SequenceEqual(values)).Mode ?? NotFound;
    }

    private static string ReadMsaaMode(IReadOnlyDictionary<string, string> video)
    {
        string samples = Get(video, "setting.msaa_samples", NotFound);
        if (samples == NotFound) return NotFound;
        if (Get(video, "setting.r_csgo_cmaa_enable", "0") == "1") return "cmaa2";
        return MsaaModes.FirstOrDefault(x => x.Cmaa == "0" && x.Samples == samples).Mode ?? samples;
    }

    private static string Get(IReadOnlyDictionary<string, string> values, string key, string fallback) =>
        values.TryGetValue(key, out string? value) ? value : fallback;
}
