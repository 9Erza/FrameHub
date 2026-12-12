using FrameHub.Core.Models.GameOptimization;
using FrameHub.Core.Services.GameOptimization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class Cs2VideoSettingsTests
{
    [TestMethod]
    public void BackupPreset_RecommendsTheValuesStoredInTheBackup()
    {
        var current = Video(vsync: "1", width: "1920");
        var backup = Video(vsync: "0", width: "1280");

        GameOptimizationPreset preset = Cs2VideoSettings.BackupPreset(current, Empty(), backup, Empty());

        GameSettingChange vsync = preset.Changes.Single(x => x.Key == "setting.mat_vsync");
        Assert.AreEqual("1", vsync.CurrentValue);
        Assert.AreEqual("0", vsync.TargetValue);
        Assert.AreEqual(GameOptimizationSettingStatus.DifferentFromBaseline, vsync.Status);
        Assert.AreEqual("1280x1080|1", preset.Changes.Single(x => x.Key == Cs2VideoSettings.ResolutionKey).TargetValue);
        Assert.IsFalse(preset.Changes.Any(x => x.IsSelected), "Nothing is restored unless the player selects it.");
    }

    [TestMethod]
    public void BackupPreset_KeepsTheCurrentValueWhenTheBackupDoesNotHaveTheSetting()
    {
        GameOptimizationPreset preset = Cs2VideoSettings.BackupPreset(Video(vsync: "1", width: "1920"), Empty(), Empty(), Empty());

        GameSettingChange vsync = preset.Changes.Single(x => x.Key == "setting.mat_vsync");
        Assert.AreEqual("1", vsync.TargetValue);
    }

    [DataTestMethod]
    [DataRow("fullscreen")]
    [DataRow("borderless")]
    [DataRow("windowed")]
    public void DisplayMode_ReadsBackWhatItWrites(string mode)
    {
        var video = Empty();
        Cs2VideoSettings.WriteDisplayMode(mode, video);

        GameOptimizationPreset preset = Cs2VideoSettings.CompetitivePreset(video, Empty());

        Assert.AreEqual(mode, preset.Changes.Single(x => x.Key == Cs2VideoSettings.DisplayModeKey).CurrentValue);
    }

    [DataTestMethod]
    [DataRow("none")]
    [DataRow("cmaa2")]
    [DataRow("2x")]
    [DataRow("4x")]
    [DataRow("8x")]
    public void MsaaMode_ReadsBackWhatItWrites(string mode)
    {
        var video = Empty();
        Cs2VideoSettings.WriteMsaaMode(mode, video);

        GameOptimizationPreset preset = Cs2VideoSettings.CompetitivePreset(video, Empty());

        Assert.AreEqual(mode, preset.Changes.Single(x => x.Key == Cs2VideoSettings.MsaaKey).CurrentValue);
    }

    private static Dictionary<string, string> Empty() => new(StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, string> Video(string vsync, string width) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["setting.mat_vsync"] = vsync,
        ["setting.defaultres"] = width,
        ["setting.defaultresheight"] = "1080",
        ["setting.aspectratiomode"] = "1"
    };
}
