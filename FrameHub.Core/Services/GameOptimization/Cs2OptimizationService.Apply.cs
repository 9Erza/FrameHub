using FrameHub.Core.Models.GameOptimization;
using FrameHub.Core.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FrameHub.Core.Services.GameOptimization;

public sealed partial class Cs2OptimizationService
{
    private sealed record PreparedConfigFile(
        string Path,
        string FileName,
        GameOptimizationTargetFile TargetFile,
        Dictionary<string, string> Replacements);

    private sealed record PreparedPresetChanges(List<PreparedConfigFile> Files, int AppliedChanges);

    public GameConfigApplyResult ApplyPreset(Cs2ConfigAnalysis analysis, GameOptimizationPreset preset)
    {
        if (!TryAcquireMutation(out IDisposable? lease))
            return new GameConfigApplyResult { Message = "Configuration changes are blocked while a benchmark is reserved or running." };
        using var mutationLease = lease;

        PreparedPresetChanges prepared;
        try
        {
            prepared = PreparePresetChanges(analysis, preset);
        }
        catch (Exception ex)
        {
            return new GameConfigApplyResult { Success = false, Message = ex.Message };
        }
        if (prepared.AppliedChanges == 0)
            return new GameConfigApplyResult { Success = true, Message = "No configuration values need changing." };

        var backup = CreateBackup(analysis);
        if (!backup.Success)
            return new GameConfigApplyResult { Success = false, Message = backup.Message };

        return WritePresetChanges(analysis, prepared, backup.BackupFolder);
    }

    private GameConfigApplyResult WritePresetChanges(Cs2ConfigAnalysis analysis, PreparedPresetChanges prepared, string backupFolder)
    {
        var originalFiles = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var attemptedFiles = new List<string>();
        try
        {
            originalFiles = CaptureOriginalFiles(analysis, prepared.Files, backupFolder);
            foreach (PreparedConfigFile file in prepared.Files)
            {
                attemptedFiles.Add(file.Path);
                WritePreparedFile(analysis, file);
            }

            return new GameConfigApplyResult
            {
                Success = true,
                BackupFolder = backupFolder,
                AppliedChanges = prepared.AppliedChanges,
                Message = $"Zastosowano wybrane ustawienia CS2: {prepared.AppliedChanges}. Kopia zapasowa: {backupFolder}"
            };
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to apply CS2 preset", ex);
            bool restored = RollBackFiles(attemptedFiles, originalFiles);
            return new GameConfigApplyResult
            {
                Success = false,
                BackupFolder = backupFolder,
                Message = $"{ex.Message} Rollback: {(attemptedFiles.Count == 0 ? "not needed" : restored ? "completed" : "incomplete; restore the retained backup manually")}.",
                RollbackAttempted = attemptedFiles.Count > 0,
                RollbackSucceeded = attemptedFiles.Count > 0 && restored
            };
        }
    }

    private Dictionary<string, byte[]> CaptureOriginalFiles(Cs2ConfigAnalysis analysis, List<PreparedConfigFile> files, string backupFolder)
    {
        var originals = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (PreparedConfigFile file in files)
        {
            ValidatePreparedTarget(analysis, file, "while preparing the preset");
            byte[] original = File.ReadAllBytes(file.Path);
            string backupPath = Path.Combine(backupFolder, file.FileName);
            if (!File.Exists(backupPath) || !original.AsSpan().SequenceEqual(File.ReadAllBytes(backupPath)))
                throw new IOException("CS2 configuration changed while its backup was being created. No changes were applied.");
            originals[file.Path] = original;
        }
        return originals;
    }

    private void WritePreparedFile(Cs2ConfigAnalysis analysis, PreparedConfigFile file)
    {
        ValidatePreparedTarget(analysis, file, "before the preset was written");
        ValveConfigParser.UpdateQuotedValueFile(file.Path, file.Replacements);
    }

    private void ValidatePreparedTarget(Cs2ConfigAnalysis analysis, PreparedConfigFile file, string stage)
    {
        string verifiedPath = ResolveConfigTarget(analysis, file.TargetFile);
        if (!string.Equals(verifiedPath, file.Path, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"A CS2 configuration path changed {stage}.");
    }

    private bool RollBackFiles(List<string> writtenFiles, Dictionary<string, byte[]> originalFiles)
    {
        bool restored = true;
        foreach (string path in writtenFiles.AsEnumerable().Reverse())
        {
            try
            {
                RollBackFile(path, originalFiles);
            }
            catch (Exception ex)
            {
                restored = false;
                _logger.Error("Failed to roll back a configuration file", ex);
            }
        }
        return restored;
    }

    private static void RollBackFile(string path, Dictionary<string, byte[]> originalFiles)
    {
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory))
            throw new InvalidDataException($"Rollback target '{path}' has no parent directory.");
        if (IsReparsePoint(directory))
            throw new InvalidDataException($"Rollback directory '{directory}' is a reparse point or link.");
        if (IsReparsePoint(path))
            throw new InvalidDataException($"Rollback target '{path}' is a reparse point or link.");

        if (!originalFiles.TryGetValue(path, out byte[]? original))
        {
            if (File.Exists(path)) File.Delete(path);
            return;
        }

        if (!File.Exists(path) || !File.ReadAllBytes(path).AsSpan().SequenceEqual(original))
            AtomicFileService.WriteAllBytesAtomic(path, original);
    }

    private PreparedPresetChanges PreparePresetChanges(Cs2ConfigAnalysis analysis, GameOptimizationPreset preset)
    {
        var selectedChanges = preset.Changes.Where(x => x.IsSelected && x.CanApply).ToList();
        if (selectedChanges.Count == 0)
            return new PreparedPresetChanges(new List<PreparedConfigFile>(), 0);

        ValidateSelectedUserdataFolder(analysis);

        var currentValues = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var filesByPath = new Dictionary<string, PreparedConfigFile>(StringComparer.OrdinalIgnoreCase);
        int appliedChanges = 0;
        foreach (GameSettingChange change in selectedChanges)
        {
            PreparedConfigFile? file = PrepareSelectedChange(analysis, change, currentValues);
            if (file is null) continue;

            MergePreparedChange(filesByPath, file);
            appliedChanges++;
        }

        List<PreparedConfigFile> files = filesByPath.Values
            .OrderBy(file => file.TargetFile == GameOptimizationTargetFile.VideoConfig ? 0 : 1)
            .ToList();
        return new PreparedPresetChanges(files, appliedChanges);
    }

    private static void MergePreparedChange(Dictionary<string, PreparedConfigFile> filesByPath, PreparedConfigFile file)
    {
        if (!filesByPath.TryGetValue(file.Path, out PreparedConfigFile? existing))
        {
            filesByPath[file.Path] = file;
            return;
        }

        foreach (var replacement in file.Replacements)
            existing.Replacements[replacement.Key] = replacement.Value;
    }

    private PreparedConfigFile? PrepareSelectedChange(
        Cs2ConfigAnalysis analysis,
        GameSettingChange change,
        Dictionary<string, Dictionary<string, string>> currentValues)
    {
        Dictionary<string, string> replacements = GetSettingReplacements(change);
        string path = ResolveConfigTarget(analysis, change.TargetFile);
        Dictionary<string, string> current = GetCurrentValues(path, currentValues);
        EnsureSelectedKeysExist(current, replacements);

        Dictionary<string, string> changed = replacements
            .Where(replacement => !string.Equals(current[replacement.Key], replacement.Value, StringComparison.Ordinal))
            .ToDictionary(replacement => replacement.Key, replacement => replacement.Value, StringComparer.OrdinalIgnoreCase);
        if (changed.Count == 0) return null;

        return new PreparedConfigFile(path, Path.GetFileName(path), change.TargetFile, changed);
    }

    private static Dictionary<string, string> GetCurrentValues(string path, Dictionary<string, Dictionary<string, string>> currentValues)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("The selected configuration file is missing.", path);
        if (!currentValues.TryGetValue(path, out Dictionary<string, string>? current))
            currentValues[path] = current = ValveConfigParser.ReadKeyValues(path);
        return current;
    }

    private static void EnsureSelectedKeysExist(Dictionary<string, string> current, Dictionary<string, string> replacements)
    {
        foreach (string key in replacements.Keys)
            if (!current.ContainsKey(key))
                throw new InvalidDataException($"Selected setting was not found: {key}");
    }

    private static Dictionary<string, string> GetSettingReplacements(GameSettingChange change)
    {
        string value = ValidateApplyValue(change);
        var replacements = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (change.Key.Equals("cs2.resolution", StringComparison.OrdinalIgnoreCase))
        {
            ValidateResolutionValue(value);
            Cs2VideoSettings.WriteResolution(value, replacements);
        }
        else if (change.Key.Equals("cs2.display_mode", StringComparison.OrdinalIgnoreCase))
        {
            ValidateDisplayModeValue(value);
            Cs2VideoSettings.WriteDisplayMode(value, replacements);
        }
        else if (change.Key.Equals("cs2.msaa_mode", StringComparison.OrdinalIgnoreCase))
        {
            Cs2VideoSettings.WriteMsaaMode(value, replacements);
        }
        else if (!change.Key.StartsWith("cs2.", StringComparison.OrdinalIgnoreCase))
        {
            replacements[change.Key] = value;
        }

        if (replacements.Count == 0)
            throw new InvalidDataException($"Unsupported setting: {change.Key}");
        return replacements;
    }

    private static string ValidateApplyValue(GameSettingChange change)
    {
        string value = GetApplyValue(change);
        if (value.IndexOfAny(['"', '\r', '\n', '\0']) >= 0)
            throw new InvalidDataException($"Invalid selected value for {change.Key}.");
        if (change.Options.Count > 0 && !change.Options.Any(option => string.Equals(option.Value, value, StringComparison.Ordinal)))
            throw new InvalidDataException($"Invalid selected value for {change.Key}.");
        return value;
    }

    private static void ValidateResolutionValue(string value)
    {
        string[] parts = value.Split('|');
        if (parts.Length != 2)
            throw new InvalidDataException("Invalid resolution selection.");

        string[] dimensions = parts[0].Split('x', 'X');
        if (dimensions.Length != 2)
            throw new InvalidDataException("Invalid resolution selection.");
        if (!IsPositiveInteger(dimensions[0]) || !IsPositiveInteger(dimensions[1]))
            throw new InvalidDataException("Invalid resolution selection.");
        if (!IsSupportedAspectMode(parts[1]))
            throw new InvalidDataException("Invalid resolution selection.");
    }

    private static bool IsPositiveInteger(string value) => int.TryParse(value, out int parsed) && parsed > 0;

    private static bool IsSupportedAspectMode(string value) => int.TryParse(value, out int aspect) && aspect is >= 0 and <= 2;

    private static void ValidateDisplayModeValue(string value)
    {
        if (value is not ("fullscreen" or "borderless" or "windowed"))
            throw new InvalidDataException("Invalid display mode selection.");
    }

    private static string GetApplyValue(GameSettingChange change) =>
        string.IsNullOrWhiteSpace(change.TargetValue) ? change.RecommendedValue : change.TargetValue;

    private static string ResolveConfigFileName(GameOptimizationTargetFile targetFile) => targetFile switch
    {
        GameOptimizationTargetFile.VideoConfig => "cs2_video.txt",
        GameOptimizationTargetFile.MachineConvars => "cs2_machine_convars.vcfg",
        _ => throw new InvalidDataException($"Unsupported configuration target: {targetFile}.")
    };

    private static void ValidateSelectedUserdataFolder(Cs2ConfigAnalysis analysis)
    {
        var selected = analysis.UserdataResolution.Selected
            ?? throw new InvalidDataException("Steam userdata account is unresolved.");
        string selectedConfig = Path.TrimEndingDirectorySeparator(Path.GetFullPath(selected.ConfigFolderPath));
        string analysisConfig = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(string.IsNullOrWhiteSpace(analysis.Paths.UserCfgFolder) ? selected.ConfigFolderPath : analysis.Paths.UserCfgFolder));
        if (IsReparsePoint(selectedConfig) || IsReparsePoint(analysisConfig))
            throw new InvalidDataException("The selected Steam account configuration directory is a reparse point or link.");
        if (!string.Equals(selectedConfig, analysisConfig, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The selected Steam account does not match the CS2 configuration path.");
    }

    private string ResolveConfigTarget(Cs2ConfigAnalysis analysis, GameOptimizationTargetFile targetFile)
    {
        ValidateSelectedUserdataFolder(analysis);
        string? path = ResolveRestoreTarget(analysis, ResolveConfigFileName(targetFile));
        return path ?? throw new InvalidDataException($"The {targetFile} configuration path is not valid.");
    }

    private string ResolveAutoexecTarget(Cs2ConfigAnalysis analysis) =>
        ResolveRestoreTarget(analysis, "autoexec.cfg")
        ?? throw new InvalidDataException("The autoexec.cfg path is not valid.");

    private void ValidateConfigPaths(Cs2ConfigAnalysis analysis)
    {
        ValidateSelectedUserdataFolder(analysis);
        foreach (string path in GetConfigFiles(analysis))
        {
            string fileName = Path.GetFileName(path);
            string? verifiedPath = ResolveRestoreTarget(analysis, fileName);
            if (verifiedPath is null || !string.Equals(verifiedPath, path, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Configuration path '{path}' is not valid.");
        }
    }
}
