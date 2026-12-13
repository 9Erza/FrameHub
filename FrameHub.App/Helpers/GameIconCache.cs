using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services.Library;

namespace FrameHub.App.Helpers;

/// <summary>
/// The one decode cache for game icons and cover art. Entries are frozen, shared across view models
/// and threads, and evicted least recently used once their decoded size passes the budget.
/// Small icons load synchronously; cover art loads on the thread pool, at most two at a time.
/// Missing files are not remembered, because art and executables can appear after an install.
/// </summary>
internal static class GameIconCache
{
    /// <summary>Decoded bytes kept: about ninety covers at <see cref="CoverPixelWidth"/>.</summary>
    internal const long ByteBudget = 32 * 1024 * 1024;

    /// <summary>Wide enough for a 160 DIP grid tile at 150% scaling.</summary>
    internal const int CoverPixelWidth = 240;

    /// <summary>The dashboard banner; one of these is shown at a time.</summary>
    internal const int HeroPixelWidth = 1200;

    private const int LargeIconSize = 256;
    private static readonly object _gate = new();
    private static readonly Dictionary<string, LinkedListNode<Entry>> _entries = new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<Entry> _lru = new();
    private static readonly SemaphoreSlim _decodeGate = new(2, 2);
    private static long _bytes;

    private sealed record Entry(string Key, ImageSource Image, long Bytes);

    internal static long CachedBytes
    {
        get { lock (_gate) return _bytes; }
    }

    /// <summary>The small shell icon of an executable.</summary>
    internal static ImageSource? GetOrLoad(string? path, int size)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        return GetOrAdd(path + "|" + size, () => ToImage(() => System.Drawing.Icon.ExtractAssociatedIcon(path), size));
    }

    /// <summary>
    /// The best local picture of a game: the launcher's portrait cover, else the large icon of its
    /// executable, else null so the view can draw initials. Never downloads anything.
    /// </summary>
    internal static async Task<ImageSource?> LoadArtAsync(LibraryItem item)
    {
        await _decodeGate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await Task.Run(() => LoadArt(item)).ConfigureAwait(false);
        }
        finally
        {
            _decodeGate.Release();
        }
    }

    /// <summary>The wide banner of a Steam game from its local cache, or null.</summary>
    internal static async Task<ImageSource?> LoadHeroAsync(LibraryItem item)
    {
        if (item.Source != LibrarySource.Steam) return null;
        await _decodeGate.WaitAsync().ConfigureAwait(true);
        try
        {
            return await Task.Run(() => SteamLibraryScanner.FindHeroPath(item.AppId) is { } path
                ? GetOrAdd(path + "|hero", () => DecodeImage(path, HeroPixelWidth))
                : null).ConfigureAwait(true);
        }
        finally
        {
            _decodeGate.Release();
        }
    }

    internal static ImageSource? LoadArt(LibraryItem item)
    {
        string? cover = item.Source == LibrarySource.Steam ? SteamLibraryScanner.FindCoverPath(item.AppId) : null;
        if (cover != null && LoadCoverFile(cover) is { } art) return art;

        string? executable = !string.IsNullOrWhiteSpace(item.IconPath) ? item.IconPath : item.ExecutablePath;
        if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable)) return null;
        return GetOrAdd(executable + "|large",
            () => ToImage(() => System.Drawing.Icon.ExtractIcon(executable, 0, LargeIconSize), LargeIconSize));
    }

    internal static ImageSource? LoadCoverFile(string path) =>
        File.Exists(path) ? GetOrAdd(path + "|cover", () => DecodeImage(path, CoverPixelWidth)) : null;

    private static ImageSource? GetOrAdd(string key, Func<ImageSource?> load)
    {
        if (TryGet(key, out ImageSource? cached)) return cached;

        ImageSource? loaded = load();
        if (loaded is null) return null;

        lock (_gate)
        {
            if (TryGet(key, out ImageSource? raced)) return raced;

            Add(new Entry(key, loaded, DecodedBytes(loaded)));
            return loaded;
        }
    }

    /// <summary>Stores the newest entry and drops the oldest ones over the budget. Call under the lock.</summary>
    private static void Add(Entry entry)
    {
        _entries[entry.Key] = _lru.AddFirst(entry);
        _bytes += entry.Bytes;
        while (_bytes > ByteBudget && _lru.Count > 1)
        {
            Entry oldest = _lru.Last!.Value;
            _lru.RemoveLast();
            _entries.Remove(oldest.Key);
            _bytes -= oldest.Bytes;
        }
    }

    private static bool TryGet(string key, out ImageSource? image)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out LinkedListNode<Entry>? node))
            {
                image = null;
                return false;
            }

            _lru.Remove(node);
            _lru.AddFirst(node);
            image = node.Value.Image;
            return true;
        }
    }

    private static long DecodedBytes(ImageSource image) =>
        image is BitmapSource bitmap ? 4L * bitmap.PixelWidth * bitmap.PixelHeight : 0;

    private static ImageSource? DecodeImage(string path, int pixelWidth)
    {
        try
        {
            // Decode at display size and close the file at once; Steam may replace it later.
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.DecodePixelWidth = pixelWidth;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // A damaged or locked image falls back to the icon.
            return null;
        }
    }

    private static ImageSource? ToImage(Func<System.Drawing.Icon?> extract, int size)
    {
        try
        {
            using var icon = extract();
            if (icon is null) return null;
            var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromWidthAndHeight(size, size));
            if (source.CanFreeze) source.Freeze();
            return source;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }
}
