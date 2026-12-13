using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>
/// Release documentation contract: the current version is declared consistently, release history
/// stays intact in both languages, published links keep resolving and the installer identity holds.
/// </summary>
[TestClass]
public sealed class ReleaseDocsTests
{
    private static readonly string[] PublishedReleases = ["1.2.0", "1.1.1", "1.1.0", "1.0.1", "1.0.0"];

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        for (int i = 0; i < 10 && dir is not null; i++)
        {
            if (File.Exists(Path.Combine(dir, "version.txt"))) return dir;
            dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
        }

        Assert.Fail("Repo root (version.txt) was not found above the test output directory.");
        throw new InvalidOperationException("unreachable");
    }

    private static string ReadRootFile(string name)
    {
        string path = Path.Combine(FindRepoRoot(), name);
        Assert.IsTrue(File.Exists(path), $"{name} must exist at the repo root.");
        return File.ReadAllText(path);
    }

    private static string CurrentVersion() => ReadRootFile("version.txt").Trim();

    [TestMethod]
    public void CurrentVersion_IsDeclaredByReadmesGuidesAndCompanion()
    {
        string version = CurrentVersion();
        Assert.AreEqual("1.2.0", version, "version.txt is the single source for the current release.");

        foreach (string name in new[] { "README.md", "README.pl.md" })
        {
            string readme = ReadRootFile(name);
            StringAssert.Contains(readme, "v" + version, $"{name} must declare the current release.");
            StringAssert.Contains(readme, "FrameHub.App/Assets/FrameHubLogo.png", $"{name} must show the official logo.");
            StringAssert.Contains(readme, $"FrameHub-Setup-{version}.exe", $"{name} must name the installer asset.");
        }

        foreach (string guide in new[] { "docs/USER_GUIDE.md", "docs/USER_GUIDE.pl.md" })
        {
            string text = ReadRootFile(guide);
            StringAssert.Contains(text, version, $"{guide} must describe the current release.");
            StringAssert.Contains(text, "RESET", $"{guide} must document the wipe confirmation.");
            StringAssert.Contains(text, "PresentMon", $"{guide} must document the optional prerequisite.");
        }

        StringAssert.Contains(ReadRootFile("FrameHub.Companion/wwwroot/index.html"), $">{version}<",
            "Companion static version placeholders must match version.txt.");
    }

    [TestMethod]
    public void Changelogs_KeepEveryReleaseNewestFirst()
    {
        foreach (string name in new[] { "CHANGELOG.md", "CHANGELOG.pl.md" })
        {
            string changelog = ReadRootFile(name);
            int previous = -1;
            foreach (string release in PublishedReleases)
            {
                int position = changelog.IndexOf($"## [{release}]", StringComparison.Ordinal);
                Assert.IsTrue(position > previous, $"{name} must list {release} after the newer releases.");
                previous = position;
            }
        }

        string english = ReadRootFile("CHANGELOG.md");
        StringAssert.Contains(english, "## [0.7.1]", "Older history must stay intact.");
        StringAssert.Contains(english, "FrameHub-Setup-1.0.1.exe", "Releases must name their installer asset.");
    }

    [TestMethod]
    public void PublishedReleaseNoteAddresses_StayAvailableInBothLanguages()
    {
        // GitHub release descriptions link these paths on main.
        foreach (string release in PublishedReleases)
        {
            string notes = ReadRootFile($"docs/RELEASE_NOTES_{release}.md");
            StringAssert.Contains(notes, "## English");
            StringAssert.Contains(notes, "## Polski");
            StringAssert.Contains(notes, $"/releases/tag/v{release}");
        }
    }

    [TestMethod]
    public void Installer_PreservesExistingUpgradeIdentity()
    {
        string installer = ReadRootFile("installer/FrameHub.iss");
        StringAssert.Contains(installer, "AppId={{A073F5F3-E7D0-45C7-A233-8A98B033385B}");
        StringAssert.Contains(installer, "UsePreviousAppDir=yes");
        StringAssert.Contains(installer, "PrivilegesRequired=admin");
    }

    [TestMethod]
    public void Documentation_LocalMarkdownLinks_Resolve()
    {
        string root = FindRepoRoot();
        List<string> broken = MarkdownFiles(root).SelectMany(file => BrokenLinks(root, file)).ToList();

        Assert.AreEqual(0, broken.Count,
            "Broken local Markdown links:\n" + string.Join("\n", broken.Take(20)));
    }

    private static IEnumerable<string> MarkdownFiles(string root) =>
        Directory.EnumerateFiles(root, "*.md")
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "docs"), "*.md", SearchOption.AllDirectories));

    private static IEnumerable<string> BrokenLinks(string root, string file)
    {
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                     File.ReadAllText(file), @"\[[^\]]*\]\(([^)]+)\)"))
        {
            string target = match.Groups[1].Value.Trim();
            if (IsExternalOrAnchor(target)) continue;

            string resolved = Path.GetFullPath(Path.Combine(
                Path.GetDirectoryName(file)!, target.Split('#')[0].Replace('/', Path.DirectorySeparatorChar)));
            if (!File.Exists(resolved) && !Directory.Exists(resolved))
            {
                yield return $"{Path.GetRelativePath(root, file)} -> {target}";
            }
        }
    }

    private static bool IsExternalOrAnchor(string target) =>
        target.StartsWith("http", StringComparison.OrdinalIgnoreCase)
        || target.StartsWith('#')
        || target.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);
}
