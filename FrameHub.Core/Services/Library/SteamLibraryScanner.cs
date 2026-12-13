using FrameHub.Core.Models.Library;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace FrameHub.Core.Services.Library;

internal enum SteamLibraryArt
{
    Cover,
    Hero
}

public sealed class SteamLibraryScanner
{
    private static readonly Regex KeyValueRegex = new("\"(?<key>[^\"]+)\"\\s+\"(?<value>[^\"]*)\"", RegexOptions.Compiled);

    public LibraryScanResult Scan()
    {
        var result = new LibraryScanResult();
        var libraries = FindSteamLibraries().Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (libraries.Count == 0)
        {
            result.Warnings.Add("Steam libraryfolders.vdf was not found.");
            return result;
        }

        foreach (string library in libraries)
        {
            string steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps)) continue;

            foreach (string manifest in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var values = ParseValveKeyValues(File.ReadAllText(manifest));
                    values.TryGetValue("appid", out string? appId);
                    values.TryGetValue("name", out string? name);
                    values.TryGetValue("installdir", out string? installDir);
                    values.TryGetValue("StateFlags", out string? stateFlags);

                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installDir)) continue;

                    string installPath = Path.Combine(steamApps, "common", installDir);
                    string? exe = ExecutableResolver.FindBestExecutable(installPath, name);

                    // A manifest also exists while a game is first downloading or after an
                    // interrupted uninstall. Without the FullyInstalled flag and without an
                    // executable it is not a playable game yet, so it is not listed.
                    if (exe == null && !IsFullyInstalled(stateFlags)) continue;

                    var item = new LibraryItem
                    {
                        DisplayName = name,
                        Source = LibrarySource.Steam,
                        Type = LibraryItemType.Game,
                        AppId = appId,
                        InstallPath = Directory.Exists(installPath) ? installPath : null,
                        ExecutablePath = exe,
                        ProcessName = ExecutableResolver.ProcessNameFromExecutable(exe),
                        IconPath = exe,
                        IsEnabled = true,
                        WatchProcess = true
                    };
                    if (LibraryItemFilter.IsSupportedLibraryItem(item)) result.Items.Add(item);
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"Steam manifest skipped: {Path.GetFileName(manifest)} ({ex.Message})");
                }
            }
        }

        return result;
    }

    /// <summary>Steam installation folders, without the extra library folders.</summary>
    private static IEnumerable<string> FindSteamRoots()
    {
        var steamRoots = new List<string>();

        TryAddRegistryValue(steamRoots, Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath");
        TryAddRegistryValue(steamRoots, Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath");
        TryAddRegistryValue(steamRoots, Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");

        string programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        if (!string.IsNullOrWhiteSpace(programFilesX86)) steamRoots.Add(Path.Combine(programFilesX86, "Steam"));

        // HKCU SteamPath is stored with forward slashes ("c:/program files (x86)/steam"), so the same
        // install appeared twice next to the Program Files fallback and every library was scanned twice.
        return steamRoots.Select(NormalizeDirectory).Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The portrait cover the Steam client already keeps on disk for a game, or null. Read only;
    /// nothing is downloaded.
    /// </summary>
    public static string? FindCoverPath(string? appId) => FindArtPath(appId, FindSteamRoots(), SteamLibraryArt.Cover);

    private static readonly string[] CoverNames = ["library_600x900.jpg", "library_capsule.jpg"];
    private static readonly string[] HeroNames = ["library_hero.jpg"];

    /// <summary>The wide banner of a game in Steam's local library cache, if Steam has downloaded one.</summary>
    public static string? FindHeroPath(string? appId) => FindArtPath(appId, FindSteamRoots(), SteamLibraryArt.Hero);

    internal static string? FindArtPath(string? appId, IEnumerable<string> steamRoots, SteamLibraryArt art)
    {
        // The id becomes part of a path, so only a plain number is accepted.
        if (string.IsNullOrEmpty(appId) || !appId.All(char.IsAsciiDigit)) return null;

        string[] names = art == SteamLibraryArt.Hero ? HeroNames : CoverNames;
        return steamRoots
            .SelectMany(ArtCandidates)
            .FirstOrDefault(File.Exists);

        // Current clients keep "<appid>\<file>" or put the image one hashed folder lower (newer games use
        // library_capsule.jpg for the cover); older clients used "<appid>_<file>".
        IEnumerable<string> ArtCandidates(string root)
        {
            string cache = Path.Combine(root, "appcache", "librarycache");
            string appDirectory = Path.Combine(cache, appId);
            yield return Path.Combine(appDirectory, names[0]);

            if (Directory.Exists(appDirectory))
            {
                foreach (string directory in Directory.EnumerateDirectories(appDirectory))
                {
                    foreach (string name in names) yield return Path.Combine(directory, name);
                }
            }

            yield return Path.Combine(cache, appId + "_" + names[0]);
        }
    }

    private static IEnumerable<string> FindSteamLibraries()
    {
        foreach (string root in FindSteamRoots())
        {
            yield return root;

            string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;

            foreach (string library in ParseLibraryFolders(File.ReadAllText(vdf)))
            {
                string normalized = NormalizeDirectory(library);
                if (Directory.Exists(normalized)) yield return normalized;
            }
        }
    }

    private static IEnumerable<string> ParseLibraryFolders(string content)
    {
        foreach (Match match in KeyValueRegex.Matches(content))
        {
            string key = match.Groups["key"].Value;
            string value = match.Groups["value"].Value.Replace("\\\\", "\\");
            if (key.Equals("path", StringComparison.OrdinalIgnoreCase) && Directory.Exists(value))
            {
                yield return value;
            }
        }
    }

    /// <summary>
    /// Flattens an appmanifest. The top-level AppState keys (appid, name, installdir,
    /// StateFlags) come before nested blocks, so the first occurrence wins and a nested
    /// key with the same name can never overwrite the game's own value.
    /// </summary>
    internal static Dictionary<string, string> ParseValveKeyValues(string content)
    {
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in KeyValueRegex.Matches(content))
        {
            values.TryAdd(match.Groups["key"].Value, match.Groups["value"].Value);
        }
        return values;
    }

    /// <summary>Steam StateFlags bit 4 = StateFullyInstalled. Unknown flags are treated as installed.</summary>
    internal static bool IsFullyInstalled(string? stateFlags) =>
        !long.TryParse(stateFlags, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long flags)
        || (flags & 4) != 0;

    internal static string NormalizeDirectory(string path)
    {
        try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim())); }
        catch { return path.Trim(); }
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
            // Registry access can fail on restricted systems.
        }
    }
}
