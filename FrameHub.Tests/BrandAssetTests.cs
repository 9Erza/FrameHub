using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>The window chrome shows the product logo, and the application icon covers the Windows sizes.</summary>
[TestClass]
public sealed class BrandAssetTests
{
    private static string ReadPath(params string[] parts)
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "version.txt")))
        {
            dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
        }

        Assert.IsNotNull(dir, "Repo root (version.txt) was not found above the test output directory.");
        return Path.Combine([dir, .. parts]);
    }

    [TestMethod]
    public void HeaderAndSetupWizard_ShowTheProductLogo()
    {
        StringAssert.Contains(File.ReadAllText(ReadPath("FrameHub.App", "Themes", "Icons.xaml")), "Assets/FrameHubLogo.png");
        StringAssert.Contains(File.ReadAllText(ReadPath("FrameHub.App", "MainWindow.xaml")), "{StaticResource AppLogoImage}");
        StringAssert.Contains(File.ReadAllText(ReadPath("FrameHub.App", "Views", "FirstRunSetupWindow.xaml")), "{StaticResource AppLogoImage}");
    }

    [TestMethod]
    public void ApplicationIcon_CarriesEveryWindowsSize()
    {
        byte[] icon = File.ReadAllBytes(ReadPath("FrameHub.App", "Assets", "FrameHub.ico"));

        // ICONDIR: entry count at offset 4, then 16 bytes per entry; a zero width means 256.
        int count = BitConverter.ToUInt16(icon, 4);
        int[] sizes = Enumerable.Range(0, count).Select(i => icon[6 + (16 * i)] is var width && width == 0 ? 256 : width).ToArray();

        CollectionAssert.AreEqual(new[] { 16, 20, 24, 32, 40, 48, 64, 128, 256 }, sizes);
    }
}
