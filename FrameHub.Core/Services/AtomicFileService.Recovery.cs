using FrameHub.Core.Logging;
using System;
using System.IO;
using System.Text;

namespace FrameHub.Core.Services
{
    /// <summary>Reading side: recovery of damaged files from their backup copies.</summary>
    public static partial class AtomicFileService
    {
        /// <summary>
        /// Parses a file written by this class and falls back to its .bak copy when the primary cannot
        /// be read or parsed. A rejected primary is kept as .corrupt and replaced by the good copy, so a
        /// later save cannot rotate damaged content over it. Returns null when nothing usable exists.
        /// </summary>
        public static T? ReadWithBackup<T>(string filePath, Func<string, T?> parse) where T : class
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
            ArgumentNullException.ThrowIfNull(parse);
            string fullPath = Path.GetFullPath(filePath);
            string backupPath = fullPath + ".bak";

            lock (GetPathLock(fullPath))
            {
                if (!File.Exists(fullPath)) return null;
                if (TryLoad(fullPath, parse, out bool readable) is { } value) return value;

                T? restored = TryLoad(backupPath, parse, out _);

                // An unreadable primary may only be locked, so it is left alone.
                if (readable) SetAsideDamagedFile(fullPath, restoreBackup: restored != null);
                return restored;
            }
        }

        private static T? TryLoad<T>(string path, Func<string, T?> parse, out bool readable) where T : class
        {
            readable = false;
            try
            {
                if (!File.Exists(path)) return null;

                string content = File.ReadAllText(path, Encoding.UTF8);
                readable = true;
                return parse(content);
            }
            catch (Exception ex)
            {
                Logger.Warn($"Failed to load '{path}'. {ex.Message}");
                return null;
            }
        }

        private static void SetAsideDamagedFile(string fullPath, bool restoreBackup)
        {
            try
            {
                File.Copy(fullPath, fullPath + ".corrupt", overwrite: true);
                if (restoreBackup) File.Copy(fullPath + ".bak", fullPath, overwrite: true);
                Logger.Warn($"Damaged file kept as '{fullPath}.corrupt'; {(restoreBackup ? "restored from backup" : "no usable backup")}.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Logger.Error($"Failed to set aside damaged file '{fullPath}'", ex);
            }
        }
    }
}
