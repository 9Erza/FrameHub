using FrameHub.Core.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Companion.Tests;

/// <summary>Keeps the whole run away from the FrameHub data folders of the account running it.</summary>
[TestClass]
public sealed class TestDataIsolationTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "FrameHub.TestData", Guid.NewGuid().ToString("N"));

    [AssemblyInitialize]
    public static void RedirectDataDirectories(TestContext context)
    {
        Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, Path.Combine(Root, "roaming"));
        Environment.SetEnvironmentVariable(AppPaths.LocalDataDirectoryVariable, Path.Combine(Root, "local"));
    }

    [AssemblyCleanup]
    public static void DeleteTestData()
    {
        try
        {
            if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"Test data left in {Root}: {ex.Message}");
        }
    }

    [TestMethod]
    public void TheRun_DoesNotUseTheAccountsDataFolders()
    {
        Assert.AreEqual(Path.Combine(Root, "roaming"), AppPaths.UserDataDirectory);
        Assert.AreEqual(Path.Combine(Root, "local"), AppPaths.LocalDataDirectory);
    }
}
