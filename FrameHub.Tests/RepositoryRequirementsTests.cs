using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>Requirements of the public repository itself: what must ship and what must never land in it.</summary>
[TestClass]
public sealed class RepositoryRequirementsTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [TestMethod]
    public void MitLicenseAndThirdPartyNotices_Ship()
    {
        string license = Path.Combine(RepoRoot, "LICENSE");
        Assert.IsTrue(File.Exists(license) && new FileInfo(license).Length > 0, "MIT LICENSE must ship.");
        string notices = Path.Combine(RepoRoot, "docs", "THIRD-PARTY-NOTICES.md");
        Assert.IsTrue(File.Exists(notices) && new FileInfo(notices).Length > 0,
            "Third-party notices must ship.");
    }

    [TestMethod]
    public void ProductSources_HoldNoEmbeddedSecrets()
    {
        string[] forbidden = ["StripeSecret", "BEGIN PRIVATE KEY"];
        string[] sources = EnumerateProductSources().ToArray();
        Assert.IsTrue(sources.Length > 0, "Sanity: product sources must be found.");
        var hits = new List<string>();
        foreach (string file in sources)
        {
            string content = File.ReadAllText(file);
            hits.AddRange(forbidden
                .Where(token => content.Contains(token, StringComparison.Ordinal))
                .Select(token => $"{Path.GetRelativePath(RepoRoot, file)}: {token}"));
        }

        Assert.AreEqual(0, hits.Count,
            "Secrets must never land in the public tree:\n" + string.Join("\n", hits));
    }

    private static IEnumerable<string> EnumerateProductSources()
    {
        string[] extensions = [".cs", ".xaml", ".js"];
        return Directory.GetDirectories(RepoRoot, "FrameHub.*")
            .Where(project => !project.EndsWith("Tests", StringComparison.OrdinalIgnoreCase))
            .SelectMany(project => Directory.GetFiles(project, "*.*", SearchOption.AllDirectories))
            .Where(path => extensions.Any(ext => path.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                && !Path.GetRelativePath(RepoRoot, path)
                    .Split(Path.DirectorySeparatorChar)
                    .Any(segment => segment is "obj" or "bin"));
    }

    private static string FindRepoRoot()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir, "FrameHub.slnx")))
            {
                return dir;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        Assert.Fail("Repo root (FrameHub.slnx) not found from test binaries.");
        throw new InvalidOperationException("unreachable");
    }
}
