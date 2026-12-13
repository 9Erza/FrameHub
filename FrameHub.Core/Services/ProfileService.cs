using FrameHub.Core.Logging;
using FrameHub.Core.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FrameHub.Core.Services
{
    /// <summary>
    /// Loads, validates, deduplicates, migrates and safely saves process optimization profiles.
    /// </summary>
    public class ProfileService
    {
        private static readonly ILogger _logger = LoggerService.Instance;
        private readonly string _filePath = AppPaths.GetUserDataFilePath("profiles.json");

        private static JsonSerializerOptions JsonOptions
        {
            get
            {
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    PropertyNameCaseInsensitive = true
                };
                options.Converters.Add(new JsonStringEnumConverter());
                return options;
            }
        }

        public List<ProcessProfile> LoadProfiles()
        {
            AppPaths.MigrateLegacyFileIfNeeded("profiles.json");

            if (!File.Exists(_filePath))
            {
                _logger.Debug("Profiles file not found - returning empty list");
                return new List<ProcessProfile>();
            }

            try
            {
                var loadedProfiles = AtomicFileService.ReadWithBackup(_filePath, json => JsonSerializer.Deserialize<List<ProcessProfile>>(json, JsonOptions))
                    ?? new List<ProcessProfile>();
                var sanitized = SanitizeProfiles(loadedProfiles).ToList();

                if (sanitized.Count != loadedProfiles.Count || !ProfilesEquivalent(sanitized, loadedProfiles))
                {
                    SaveProfiles(sanitized);
                }

                _logger.Info($"Profiles loaded: {sanitized.Count}");
                return sanitized;
            }
            catch (Exception ex)
            {
                _logger.Error("Failed to load profiles - returning empty list", ex);
                return new List<ProcessProfile>();
            }
        }

        public void SaveProfiles(IEnumerable<ProcessProfile> profiles)
        {
            try
            {
                var sanitized = SanitizeProfiles(profiles).ToList();
                string jsonContent = JsonSerializer.Serialize(sanitized, JsonOptions);

                // Validate the serialized JSON before replacing the live file.
                _ = JsonSerializer.Deserialize<List<ProcessProfile>>(jsonContent, JsonOptions);

                AtomicFileService.WriteAllTextAtomic(_filePath, jsonContent);
                _logger.Info($"Profiles saved: {sanitized.Count}");
            }
            catch (Exception ex)
            {
                _logger.Error("Failed to save profiles", ex);
            }
        }

        public static IEnumerable<ProcessProfile> SanitizeProfiles(IEnumerable<ProcessProfile> profiles)
        {
            return profiles
                .Where(p => p != null)
                .Select(SanitizeProfile)
                .Where(p => !string.IsNullOrWhiteSpace(p.ProcessName))
                .Where(p => p.AffinityMask != 0)
                .Where(p => p.ApplyPriority || p.ApplyCoreOptimization)
                .GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderBy(p => p.UpdatedAt).Last())
                .OrderBy(p => p.DisplayName, StringComparer.OrdinalIgnoreCase);
        }

        private static ProcessProfile SanitizeProfile(ProcessProfile profile)
        {
            profile.SchemaVersion = 3;
            profile.Id = string.IsNullOrWhiteSpace(profile.Id) ? Guid.NewGuid().ToString("N") : profile.Id;
            profile.ProcessName = NormalizeProcessName(profile.ProcessName);
            profile.DisplayName = string.IsNullOrWhiteSpace(profile.DisplayName) ? profile.ProcessName : profile.DisplayName;
            profile.ExecutablePath = NormalizeExecutablePath(profile.ExecutablePath);
            profile.LibraryItemId = string.IsNullOrWhiteSpace(profile.LibraryItemId) ? null : profile.LibraryItemId.Trim();
            profile.Priority = PriorityService.Normalize(profile.Priority, allowRealtime: true);
            profile.CreatedAt = profile.CreatedAt == default ? DateTime.UtcNow : profile.CreatedAt;
            profile.UpdatedAt = profile.UpdatedAt == default ? DateTime.UtcNow : profile.UpdatedAt;

            // Preserve old profile behavior: legacy profiles without these fields apply both parts.
            profile.ApplyPriority = profile.ApplyPriority;
            profile.ApplyCoreOptimization = profile.ApplyCoreOptimization;

#pragma warning disable CS0618
            if ((int)profile.OptimizationMode == 2)
            {
                profile.OptimizationMode = OptimizationMode.Affinity;
            }
#pragma warning restore CS0618

            return profile;
        }

        public static string NormalizeProcessName(string? processName)
        {
            string value = processName?.Trim() ?? string.Empty;
            return value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                ? Path.GetFileNameWithoutExtension(value)
                : value;
        }

        public static string? NormalizeExecutablePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try { return Path.GetFullPath(path.Trim()); }
            catch { return path.Trim(); }
        }

        /// <summary>The profile a library item runs with: by stored id, by library id, then by process identity.</summary>
        public static ProcessProfile? FindLinked(IEnumerable<ProcessProfile> profiles, Models.Library.LibraryItem item)
        {
            var all = profiles as IReadOnlyCollection<ProcessProfile> ?? profiles.ToList();
            var byId = string.IsNullOrWhiteSpace(item.LinkedProfileId)
                ? null
                : all.FirstOrDefault(p => p.Id.Equals(item.LinkedProfileId, StringComparison.OrdinalIgnoreCase));

            return byId
                ?? all.FirstOrDefault(p => p.LibraryItemId?.Equals(item.Id, StringComparison.OrdinalIgnoreCase) == true)
                ?? all.FirstOrDefault(p => MatchesIdentity(p, item.ProcessName, item.ExecutablePath));
        }

        /// <summary>Path-bound profiles never fall back to a same-name executable.</summary>
        public static bool MatchesIdentity(ProcessProfile profile, string? processName, string? executablePath)
        {
            if (!NormalizeProcessName(profile.ProcessName).Equals(NormalizeProcessName(processName), StringComparison.OrdinalIgnoreCase)) return false;
            string? profilePath = NormalizeExecutablePath(profile.ExecutablePath);
            return profilePath is null || (NormalizeExecutablePath(executablePath) is string path && profilePath.Equals(path, StringComparison.OrdinalIgnoreCase));
        }

        private static bool ProfilesEquivalent(IReadOnlyList<ProcessProfile> left, IReadOnlyList<ProcessProfile> right)
        {
            if (left.Count != right.Count) return false;

            for (int i = 0; i < left.Count; i++)
            {
                if (!string.Equals(left[i].ProcessName, NormalizeProcessName(right[i].ProcessName), StringComparison.OrdinalIgnoreCase)) return false;
                if (left[i].SchemaVersion != right[i].SchemaVersion) return false;
                if (!string.Equals(left[i].ExecutablePath, NormalizeExecutablePath(right[i].ExecutablePath), StringComparison.OrdinalIgnoreCase)) return false;
                if (left[i].AffinityMask != right[i].AffinityMask) return false;
                if (!string.Equals(left[i].LibraryItemId, right[i].LibraryItemId, StringComparison.OrdinalIgnoreCase)) return false;
                if (left[i].Priority != PriorityService.Normalize(right[i].Priority, allowRealtime: true)) return false;
                if (left[i].OptimizationMode != right[i].OptimizationMode) return false;
                if (left[i].IsEnabled != right[i].IsEnabled) return false;
                if (left[i].ApplyPriority != right[i].ApplyPriority) return false;
                if (left[i].ApplyCoreOptimization != right[i].ApplyCoreOptimization) return false;
            }

            return true;
        }
    }
}
