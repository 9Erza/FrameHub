using System.Windows.Media;
using System.Windows.Media.Imaging;
using FrameHub.App.Helpers;
using FrameHub.Core.Models.Library;
using FrameHub.Core.Services.Library;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>Game art comes only from files already on the PC and stays within a fixed memory budget.</summary>
[TestClass]
public sealed class GameArtTests
{
    private string _steam = null!;

    [TestInitialize]
    public void Setup()
    {
        _steam = Path.Combine(Path.GetTempPath(), "FrameHub.GameArtTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_steam, "appcache", "librarycache"));
    }

    [TestCleanup]
    public void Cleanup()
    {
        try { Directory.Delete(_steam, recursive: true); } catch (IOException) { }
    }

    [DataTestMethod]
    [DataRow(@"730\library_600x900.jpg")]
    [DataRow(@"730\1aa20f983639643d7961f3ffcadf63bd3c49362f\library_600x900.jpg")]
    [DataRow(@"730\6399de67cce3cecadce7900e03f6e09ff910a235\library_capsule.jpg")]
    [DataRow("730_library_600x900.jpg")]
    public void SteamCover_IsFoundInEveryKnownCacheLayout(string relative)
    {
        string cover = CacheFile(relative);
        File.WriteAllBytes(cover, [1]);

        Assert.AreEqual(cover, SteamLibraryScanner.FindArtPath("730", [_steam], SteamLibraryArt.Cover));
    }

    [TestMethod]
    public void SteamCover_IgnoresOtherImagesAndUnsafeIds()
    {
        File.WriteAllBytes(CacheFile(@"730\header.jpg"), [1]);
        File.WriteAllBytes(CacheFile(@"730\library_600x900.jpg"), [1]);

        Assert.IsNull(SteamLibraryScanner.FindArtPath("731", [_steam], SteamLibraryArt.Cover));
        Assert.IsNull(SteamLibraryScanner.FindArtPath(@"..\librarycache\730", [_steam], SteamLibraryArt.Cover));
        Assert.IsNull(SteamLibraryScanner.FindArtPath("", [_steam], SteamLibraryArt.Cover));
        Assert.IsNull(SteamLibraryScanner.FindArtPath(null, [_steam], SteamLibraryArt.Cover));
    }

    [TestMethod]
    public void CoverFile_IsDecodedAtDisplaySize_Frozen_AndNotKeptOpen()
    {
        string cover = CacheFile("cover.png");
        WritePng(cover, 600, 900);

        var image = (BitmapSource)GameIconCache.LoadCoverFile(cover)!;

        Assert.AreEqual(GameIconCache.CoverPixelWidth, image.PixelWidth);
        Assert.IsTrue(image.IsFrozen);
        Assert.AreSame(image, GameIconCache.LoadCoverFile(cover), "A second request must come from the cache.");
        File.Delete(cover);
    }

    [TestMethod]
    public void DamagedCover_IsSkippedInsteadOfThrowing()
    {
        string cover = CacheFile("broken.jpg");
        File.WriteAllBytes(cover, [1, 2, 3]);

        Assert.IsNull(GameIconCache.LoadCoverFile(cover));
    }

    [TestMethod]
    public void Cache_StaysWithinItsByteBudget()
    {
        ImageSource? first = null;
        for (int i = 0; i < 110; i++)
        {
            string cover = CacheFile($"budget-{i}.png");
            WritePng(cover, 240, 360);
            ImageSource? image = GameIconCache.LoadCoverFile(cover);
            first ??= image;
            Assert.IsTrue(GameIconCache.CachedBytes <= GameIconCache.ByteBudget, $"Budget passed after {i + 1} covers.");
        }

        Assert.AreNotSame(first, GameIconCache.LoadCoverFile(CacheFile("budget-0.png")), "The oldest cover must be evicted.");
    }

    [TestMethod]
    public async Task Art_UsesTheExecutableIconWithoutACover_AndNothingWithoutFiles()
    {
        string systemExe = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        var game = new LibraryItem { Source = LibrarySource.Manual, ExecutablePath = systemExe };

        var icon = (BitmapSource?)await GameIconCache.LoadArtAsync(game);

        Assert.IsNotNull(icon);
        Assert.IsTrue(icon!.PixelWidth > 32, "Art must use the large icon, not the 32 px shell icon.");
        Assert.IsNull(await GameIconCache.LoadArtAsync(new LibraryItem { ExecutablePath = CacheFile("missing.exe") }));
    }

    [TestMethod]
    public void AttachedArt_AppearsOnTheElement_AndFillsOnlyWithAPortraitCover()
    {
        string cover = CacheFile("attached.png");
        WritePng(cover, 600, 900);
        string icon = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                System.Threading.SynchronizationContext.SetSynchronizationContext(
                    new System.Windows.Threading.DispatcherSynchronizationContext());
                var image = new System.Windows.Controls.Image();
                GameArt.SetIconInset(image, new System.Windows.Thickness(10));
                GameArt.SetItem(image, new LibraryItem { Source = LibrarySource.Manual, ExecutablePath = icon });

                var frame = new System.Windows.Threading.DispatcherFrame();
                var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
                var waited = System.Diagnostics.Stopwatch.StartNew();
                timer.Tick += (_, _) => frame.Continue = image.Source is null && waited.Elapsed < TimeSpan.FromSeconds(10);
                timer.Start();
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                timer.Stop();

                Assert.IsNotNull(image.Source);
                Assert.AreEqual(Stretch.Uniform, image.Stretch);
                Assert.AreEqual(new System.Windows.Thickness(10), image.Margin);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(30)));
        if (failure is not null) Assert.Fail(failure.ToString());
    }

    [TestMethod]
    public void Initials_TakeTheFirstTwoWords()
    {
        Assert.AreEqual("CS", GameArt.Initials("Counter-Strike 2"));
        Assert.AreEqual("P", GameArt.Initials("portal"));
        Assert.AreEqual("W3", GameArt.Initials("Witcher 3: Wild Hunt"));
        Assert.AreEqual(string.Empty, GameArt.Initials("  "));
        Assert.AreEqual(string.Empty, GameArt.Initials(null));
    }

    private string CacheFile(string relative)
    {
        string path = Path.Combine(_steam, "appcache", "librarycache", relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    private static void WritePng(string path, int width, int height)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(
            width, height, 96, 96, PixelFormats.Bgr32, null, new byte[width * height * 4], width * 4)));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }
}
