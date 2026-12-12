using FrameHub.Core.Models.GameOptimization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ConfigFixture = FrameHub.Tests.Cs2ConfigWorkflowTests.ConfigFixture;

namespace FrameHub.Tests;

/// <summary>A restore overwrites the player's current settings, so those files are kept first.</summary>
[TestClass]
public sealed class Cs2RestoreSafetyTests
{
    private const string TunedSettings = "\"video.cfg\"\n{\n\t\"setting.mat_vsync\"\t\"0\"\n}\n";

    [TestMethod]
    public void RestoreLatestBackup_KeepsTheFilesItReplaces()
    {
        using var fixture = new ConfigFixture();
        byte[] original = File.ReadAllBytes(fixture.Video);
        byte[] tuned = BackUpThenTune(fixture);

        Assert.IsTrue(fixture.Service.RestoreLatestBackup(fixture.Analysis).Success);

        string kept = Directory.GetFiles(KeptRoot(fixture), "cs2_video.txt", SearchOption.AllDirectories).Single();
        CollectionAssert.AreEqual(tuned, File.ReadAllBytes(kept));
        Assert.IsTrue(fixture.Service.RestoreLatestBackup(fixture.Analysis).Success);
        CollectionAssert.AreEqual(original, File.ReadAllBytes(fixture.Video), "Kept files must never become the latest backup.");
    }

    [TestMethod]
    public void RestoreLatestBackup_WhenTheFilesCannotBeKept_ChangesNothing()
    {
        using var fixture = new ConfigFixture();
        byte[] tuned = BackUpThenTune(fixture);
        File.WriteAllText(KeptRoot(fixture), "a file blocks the folder");

        GameConfigBackupResult result = fixture.Service.RestoreLatestBackup(fixture.Analysis);

        Assert.IsFalse(result.Success);
        CollectionAssert.AreEqual(tuned, File.ReadAllBytes(fixture.Video));
    }

    private static string KeptRoot(ConfigFixture fixture) => Path.Combine(fixture.Backups, "before-restore");

    private static byte[] BackUpThenTune(ConfigFixture fixture)
    {
        Assert.IsTrue(fixture.Service.CreateBackup(fixture.Analysis).Success);
        File.WriteAllText(fixture.Video, TunedSettings);
        return File.ReadAllBytes(fixture.Video);
    }
}
