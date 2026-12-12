using FrameHub.Core.Logging;
using FrameHub.Core.Models.GameOptimization;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services;
using FrameHub.Core.Services.Benchmarking;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace FrameHub.Core.Services.GameOptimization;

public sealed partial class Cs2OptimizationService
{
    private readonly ILogger _logger = LoggerService.Instance;
    private readonly string _backupRoot;
    private readonly IBenchmarkOperationArbiter? _arbiter;

    public Cs2OptimizationService(string? backupRoot = null, IBenchmarkOperationArbiter? arbiter = null)
    {
        _backupRoot = backupRoot ?? Path.Combine(AppPaths.UserDataDirectory, "Backups", "CS2");
        _arbiter = arbiter;
    }

    public bool IsCs2LibraryItem(LibraryItem? item)
    {
        if (item == null) return false;
        if (string.Equals(item.AppId, "730", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(item.ProcessName, "cs2", StringComparison.OrdinalIgnoreCase)) return true;
        if ((item.DisplayName ?? string.Empty).Contains("Counter-Strike 2", StringComparison.OrdinalIgnoreCase)) return true;
        return (item.ExecutablePath ?? string.Empty).EndsWith("cs2.exe", StringComparison.OrdinalIgnoreCase);
    }

    public Cs2ConfigAnalysis Analyze(LibraryItem item, string? selectedUserdataId = null, string? selectedUserdataPath = null)
    {
        var resolution = ResolveUserdataAccounts(FindSteamRoots(), selectedUserdataId, selectedUserdataPath);
        var paths = DetectConfigPaths(item, resolution.Selected);
        var video = ValveConfigParser.ReadKeyValues(paths.VideoConfigPath);
        var machine = ValveConfigParser.ReadKeyValues(paths.MachineConvarsPath);

        var analysis = new Cs2ConfigAnalysis
        {
            IsDetected = paths.IsComplete,
            Paths = paths,
            UserdataResolution = resolution,
            VideoSettings = video,
            MachineConvars = machine,
            StatusMessage = paths.IsComplete ? "Wykryto konfigurację CS2." : "Nie znaleziono konfiguracji obrazu CS2. Dodaj ręcznie folder userdata Steam albo uruchom CS2 przynajmniej raz.",
        };

        if (!resolution.IsResolved)
        {
            analysis.StatusMessage = resolution.Candidates.Count > 1
                ? "Multiple Steam userdata profiles were detected. Select the account used by Counter-Strike 2."
                : "No valid Steam userdata profile with CS2 configuration was found.";
        }

        analysis.Summary = Cs2VideoSettings.Summarize(video);
        if (!resolution.IsResolved) return analysis;

        var backupSettings = ReadLatestBackupSettings(analysis);
        if (backupSettings?.Video is { Count: > 0 })
        {
            analysis.Presets.Add(Cs2VideoSettings.BackupPreset(video, machine, backupSettings.Video, backupSettings.Machine));
        }

        analysis.Presets.Add(Cs2VideoSettings.CompetitivePreset(video, machine));

        var baseline = analysis.Presets.FirstOrDefault(x => x.Id == "cs2_competitive_baseline") ?? analysis.Presets.FirstOrDefault();
        if (baseline != null)
        {
            analysis.BaselineTotalSettings = baseline.Changes.Count(x => x.Status != GameOptimizationSettingStatus.ReadOnly && x.Status != GameOptimizationSettingStatus.NotDetected);
            analysis.BaselineMatchedSettings = baseline.Changes.Count(x => x.Status == GameOptimizationSettingStatus.MatchesBaseline || x.Status == GameOptimizationSettingStatus.OptionalPreference);
        }

        return analysis;
    }

    public GameConfigBackupResult CreateBackup(Cs2ConfigAnalysis analysis)
    {
        try
        {
            if (!analysis.UserdataResolution.IsResolved)
            {
                return new GameConfigBackupResult { Success = false, Message = "Steam userdata account is unresolved." };
            }
            if (!analysis.Paths.IsComplete)
            {
                return new GameConfigBackupResult { Success = false, Message = "Nie wykryto konfiguracji CS2." };
            }

            ValidateConfigPaths(analysis);
            string backupRoot = CreateVerifiedBackup(analysis);

            return new GameConfigBackupResult
            {
                Success = true,
                BackupFolder = backupRoot,
                Message = $"Utworzono kopię zapasową: {backupRoot}"
            };
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to create CS2 config backup", ex);
            return new GameConfigBackupResult { Success = false, Message = ex.Message };
        }
    }

    public GameConfigBackupResult RestoreLatestBackup(Cs2ConfigAnalysis analysis)
    {
        if (!TryAcquireMutation(out IDisposable? lease))
            return new GameConfigBackupResult { Message = "Configuration changes are blocked while a benchmark is reserved or running." };
        using var mutationLease = lease;
        string? latest = null;
        try
        {
            if (!analysis.UserdataResolution.IsResolved)
            {
                return new GameConfigBackupResult { Success = false, Message = "Steam userdata account is unresolved." };
            }
            ValidateSelectedUserdataFolder(analysis);
            latest = FindLatestBackupDirectory(analysis);
            if (latest == null) return new GameConfigBackupResult { Success = false, Message = "Nie znaleziono kopii zapasowej CS2." };

            int restored = RestoreVerifiedBackup(analysis, latest);

            return new GameConfigBackupResult
            {
                Success = restored > 0,
                BackupFolder = latest,
                Message = restored > 0 ? $"Przywrócono pliki konfiguracji CS2: {restored}. Źródło: {latest}" : $"Znaleziono ostatnią kopię, ale nie wykryto pasującej aktualnej ścieżki konfiguracji: {latest}"
            };
        }
        catch (BackupRestoreException ex)
        {
            _logger.Error("Failed to restore CS2 backup", ex);
            return new GameConfigBackupResult
            {
                Success = false,
                BackupFolder = latest ?? string.Empty,
                Message = ex.Message,
                RollbackAttempted = ex.RollbackAttempted,
                RollbackSucceeded = ex.RollbackSucceeded
            };
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to restore CS2 backup", ex);
            return new GameConfigBackupResult { Success = false, BackupFolder = latest ?? string.Empty, Message = ex.Message };
        }
    }

    public string? GetAutoexecPath(Cs2ConfigAnalysis? analysis)
    {
        string? cfgFolder = analysis?.Paths.GameCfgFolder;
        return string.IsNullOrWhiteSpace(cfgFolder) ? null : Path.Combine(cfgFolder, "autoexec.cfg");
    }

    public Cs2AutoexecResult LoadAutoexec(Cs2ConfigAnalysis analysis, bool createIfMissing)
    {
        IDisposable? lease = null;
        if (createIfMissing && !TryAcquireMutation(out lease))
            return new Cs2AutoexecResult { Message = "Configuration changes are blocked while a benchmark is reserved or running." };
        using var mutationLease = lease;
        try
        {
            if (!analysis.UserdataResolution.IsResolved)
            {
                return new Cs2AutoexecResult { Success = false, Message = "Steam userdata account is unresolved." };
            }
            ValidateSelectedUserdataFolder(analysis);
            string? path = GetAutoexecPath(analysis);
            if (string.IsNullOrWhiteSpace(path))
            {
                return new Cs2AutoexecResult
                {
                    Success = false,
                    Message = "Nie wykryto folderu cfg gry CS2. Najpierw otwórz CS2 z biblioteki Steam albo ustaw ścieżkę do pliku EXE."
                };
            }
            path = ResolveAutoexecTarget(analysis);

            if (!File.Exists(path))
            {
                if (!createIfMissing)
                {
                    return new Cs2AutoexecResult
                    {
                        Success = true,
                        Exists = false,
                        Path = path,
                        Content = string.Empty,
                        Message = "autoexec.cfg does not exist yet. Click create/open to generate an empty file."
                    };
                }

                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                path = ResolveAutoexecTarget(analysis);
                AtomicFileService.WriteAllTextAtomicWithoutBom(path, string.Empty);
            }

            return new Cs2AutoexecResult
            {
                Success = true,
                Exists = true,
                Path = path,
                Content = File.ReadAllText(path),
                Message = File.Exists(path) ? $"Loaded autoexec.cfg: {path}" : $"Created autoexec.cfg: {path}"
            };
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to load CS2 autoexec.cfg", ex);
            return new Cs2AutoexecResult { Success = false, Message = ex.Message };
        }
    }

    public GameConfigApplyResult SaveAutoexec(Cs2ConfigAnalysis analysis, string content)
    {
        if (!TryAcquireMutation(out IDisposable? lease))
            return new GameConfigApplyResult { Message = "Configuration changes are blocked while a benchmark is reserved or running." };
        using var mutationLease = lease;
        try
        {
            if (!analysis.UserdataResolution.IsResolved)
            {
                return new GameConfigApplyResult { Success = false, Message = "Steam userdata account is unresolved." };
            }
            string? path = GetAutoexecPath(analysis);
            if (string.IsNullOrWhiteSpace(path))
            {
                return new GameConfigApplyResult { Success = false, Message = "Nie wykryto folderu cfg gry CS2." };
            }
            path = ResolveAutoexecTarget(analysis);

            var backup = CreateBackup(analysis);
            if (!backup.Success) return new GameConfigApplyResult { Success = false, Message = backup.Message };
            string backupFolder = backup.BackupFolder;

            path = ResolveRestoreTarget(analysis, "autoexec.cfg")
                ?? throw new InvalidDataException("The autoexec.cfg path is not valid.");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AtomicFileService.WriteAllTextAtomicWithoutBom(path, NormalizeAutoexecContent(content));

            return new GameConfigApplyResult
            {
                Success = true,
                BackupFolder = backupFolder,
                AppliedChanges = 1,
                Message = string.IsNullOrWhiteSpace(backupFolder)
                    ? $"Zapisano autoexec.cfg: {path}"
                    : $"Zapisano autoexec.cfg: {path}. Kopia zapasowa: {backupFolder}"
            };
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to save CS2 autoexec.cfg", ex);
            return new GameConfigApplyResult { Success = false, Message = ex.Message };
        }
    }

    private bool TryAcquireMutation(out IDisposable? lease)
    {
        lease = null;
        return _arbiter is null || _arbiter.TryAcquireExternalMutation(out lease);
    }

    private static string NormalizeAutoexecContent(string content)
    {
        if (string.IsNullOrEmpty(content)) return string.Empty;
        string normalized = content.Replace("\r\n", "\n").Replace("\r", "\n");
        return normalized.Replace("\n", Environment.NewLine).TrimEnd() + Environment.NewLine;
    }


    private Cs2ConfigPaths DetectConfigPaths(LibraryItem item, SteamUserdataAccountCandidate? account)
    {
        var paths = new Cs2ConfigPaths();
        paths.GameCfgFolder = DetectGameCfgFolder(item);

        if (account != null)
        {
            string folder = account.ConfigFolderPath;
            string video = Path.Combine(folder, "cs2_video.txt");
            if (!File.Exists(video)) return paths;

            paths.UserCfgFolder = folder;
            paths.UserDataLocalFolder = Directory.GetParent(folder)?.FullName;
            paths.VideoConfigPath = video;
            paths.MachineConvarsPath = Path.Combine(folder, "cs2_machine_convars.vcfg");
            paths.UserConvarsPath = Directory.EnumerateFiles(folder, "cs2_user_convars_*_slot*.vcfg", SearchOption.TopDirectoryOnly).FirstOrDefault();
            paths.UserKeysPath = Directory.EnumerateFiles(folder, "cs2_user_keys_*_slot*.vcfg", SearchOption.TopDirectoryOnly).FirstOrDefault();
        }

        return paths;
    }

    private static string? DetectGameCfgFolder(LibraryItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.InstallPath))
        {
            string candidate = Path.Combine(item.InstallPath, "game", "csgo", "cfg");
            if (Directory.Exists(candidate)) return candidate;
        }

        if (!string.IsNullOrWhiteSpace(item.ExecutablePath))
        {
            string? dir = Path.GetDirectoryName(item.ExecutablePath);
            while (!string.IsNullOrWhiteSpace(dir))
            {
                string candidate = Path.Combine(dir, "game", "csgo", "cfg");
                if (Directory.Exists(candidate)) return candidate;
                dir = Directory.GetParent(dir)?.FullName;
            }
        }

        return null;
    }

    public static Cs2UserdataResolution ResolveUserdataAccounts(IEnumerable<string> steamRoots, string? rememberedUserdataId, string? rememberedUserdataPath = null)
    {
        var candidates = new List<SteamUserdataAccountCandidate>();
        foreach (string root in steamRoots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string userdata = Path.Combine(root, "userdata");
            if (!Directory.Exists(userdata)) continue;

            foreach (string user in Directory.EnumerateDirectories(userdata, "*", SearchOption.TopDirectoryOnly))
            {
                string cfg = Path.Combine(user, "730", "local", "cfg");
                if (!File.Exists(Path.Combine(cfg, "cs2_video.txt"))) continue;
                candidates.Add(new SteamUserdataAccountCandidate { UserdataId = Path.GetFileName(user), DirectoryPath = NormalizePath(user)!, ConfigFolderPath = NormalizePath(cfg)! });
            }
        }

        var result = new Cs2UserdataResolution { Candidates = candidates.OrderBy(x => x.UserdataId, StringComparer.Ordinal).ToList() };
        if (result.Candidates.Count == 1) result.Selected = result.Candidates[0];
        else if (!string.IsNullOrWhiteSpace(rememberedUserdataId))
        {
            var idMatches = result.Candidates.Where(x => x.UserdataId.Equals(rememberedUserdataId.Trim(), StringComparison.Ordinal)).ToList();
            if (idMatches.Count == 1) result.Selected = idMatches[0];
            else if (idMatches.Count > 1 && NormalizePath(rememberedUserdataPath) is string rememberedPath)
            {
                result.Selected = idMatches.FirstOrDefault(x => x.DirectoryPath.Equals(rememberedPath, StringComparison.OrdinalIgnoreCase));
            }
        }
        return result;
    }

    private static string? NormalizePath(string? path) { try { return string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path); } catch { return path; } }

    private static IEnumerable<string> FindSteamRoots()
    {
        var roots = new List<string>();
        TryAddRegistryValue(roots, Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
        TryAddRegistryValue(roots, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        TryAddRegistryValue(roots, Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");
        string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(pf86)) roots.Add(Path.Combine(pf86, "Steam"));
        return roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static void TryAddRegistryValue(List<string> list, RegistryKey root, string path, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(path);
            string? value = key?.GetValue(valueName)?.ToString();
            if (!string.IsNullOrWhiteSpace(value)) list.Add(value);
        }
        catch
        {
        }
    }


    private Cs2BackupSettings? ReadLatestBackupSettings(Cs2ConfigAnalysis analysis)
    {
        try
        {
            string? latest = FindLatestBackupDirectory(analysis);
            if (latest == null) return null;

            string video = Path.Combine(latest, "cs2_video.txt");
            if (!File.Exists(video)) return null;

            string machine = Path.Combine(latest, "cs2_machine_convars.vcfg");
            return new Cs2BackupSettings
            {
                Video = ValveConfigParser.ReadKeyValues(video),
                Machine = File.Exists(machine)
                    ? ValveConfigParser.ReadKeyValues(machine)
                    : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            };
        }
        catch
        {
            return null;
        }
    }

    private string GetAccountBackupRoot(Cs2ConfigAnalysis analysis)
    {
        var account = analysis.UserdataResolution.Selected ?? throw new InvalidOperationException("Steam userdata account is unresolved.");
        string safeId = new string(account.UserdataId.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());
        string normalizedPath = NormalizePath(account.DirectoryPath)?.ToUpperInvariant() ?? account.DirectoryPath;
        string pathHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizedPath)))[..8];
        return Path.Combine(_backupRoot, $"{safeId}_{pathHash}");
    }

    private string? FindLatestBackupDirectory(Cs2ConfigAnalysis analysis)
    {
        var candidates = new List<string>();
        string accountRoot = GetAccountBackupRoot(analysis);
        if (Directory.Exists(accountRoot)) candidates.AddRange(Directory.GetDirectories(accountRoot));

        // Old backups had no account identity. They are safe to offer only when one account is valid.
        if (analysis.UserdataResolution.Candidates.Count == 1)
        {
            string legacyRoot = _backupRoot;
            if (Directory.Exists(legacyRoot))
            {
                candidates.AddRange(Directory.GetDirectories(legacyRoot)
                    .Where(path => File.Exists(Path.Combine(path, "cs2_video.txt")) || File.Exists(Path.Combine(path, "autoexec.cfg"))));
            }
        }

        return candidates.Where(path => !Path.GetFileName(path).StartsWith('.')
                && !IsReparsePoint(path)
                && File.Exists(Path.Combine(path, "cs2_video.txt")))
            .OrderByDescending(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase).FirstOrDefault();
    }

    private sealed class Cs2BackupSettings
    {
        public Dictionary<string, string> Video { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Machine { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
