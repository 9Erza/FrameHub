using FrameHub.Core.Models.GameOptimization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ConfigFixture = FrameHub.Tests.Cs2ConfigWorkflowTests.ConfigFixture;

namespace FrameHub.Tests;

/// <summary>CS2 reads its config files directly, so FrameHub writes them without a byte order mark.</summary>
[TestClass]
public sealed class Cs2ConfigEncodingTests
{
    [TestMethod]
    public void SaveAutoexec_WritesNoByteOrderMark()
    {
        using var fixture = new ConfigFixture();
        string autoexec = Path.Combine(fixture.Analysis.Paths.GameCfgFolder!, "autoexec.cfg");

        Assert.IsTrue(fixture.Service.SaveAutoexec(fixture.Analysis, "fps_max 0").Success);

        Assert.AreEqual((byte)'f', File.ReadAllBytes(autoexec)[0]);
    }

    [TestMethod]
    public void LoadAutoexec_CreatesAnEmptyFile()
    {
        using var fixture = new ConfigFixture();

        Cs2AutoexecResult result = fixture.Service.LoadAutoexec(fixture.Analysis, createIfMissing: true);

        Assert.IsTrue(result.Success, result.Message);
        Assert.AreEqual(0L, new FileInfo(result.Path).Length);
    }

    [TestMethod]
    public void ApplyPreset_WritesNoByteOrderMark()
    {
        using var fixture = new ConfigFixture();

        Assert.IsTrue(fixture.Service.ApplyPreset(fixture.Analysis, fixture.Preset()).Success);

        Assert.AreEqual((byte)'"', File.ReadAllBytes(fixture.Video)[0]);
    }
}
