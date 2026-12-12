using FrameHub.App.ViewModels;
using FrameHub.Companion;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class PairingEndpointTests
{
    private static readonly CompanionStatusInfo Bound = new()
    {
        BoundAddress = "http://127.0.0.1:5001",
        LanBoundAddress = "http://192.168.1.20:5002",
        Port = 5000
    };

    [TestMethod]
    public void LanEnabled_AdvertisesTheLanEndpoint()
    {
        Assert.AreEqual(("192.168.1.20", 5002), SettingsViewModel.ResolvePairingEndpoint(Bound, lanEnabled: true, configuredPort: 0));
    }

    [TestMethod]
    public void LanEnabled_WithoutHealthyLanEndpoint_NeverFallsBackToLoopback()
    {
        Assert.IsNull(SettingsViewModel.ResolvePairingEndpoint(Bound with { LanFaulted = true }, lanEnabled: true, configuredPort: 0));
        Assert.IsNull(SettingsViewModel.ResolvePairingEndpoint(Bound with { LanBoundAddress = null }, lanEnabled: true, configuredPort: 0));
        Assert.IsNull(SettingsViewModel.ResolvePairingEndpoint(Bound with { LanBoundAddress = "not a uri" }, lanEnabled: true, configuredPort: 0));
    }

    [TestMethod]
    public void LanDisabled_UsesTheLoopbackEndpointOrItsPortFallbacks()
    {
        Assert.AreEqual(("127.0.0.1", 5001), SettingsViewModel.ResolvePairingEndpoint(Bound, lanEnabled: false, configuredPort: 6000));

        var unbound = Bound with { BoundAddress = null };
        Assert.AreEqual(("127.0.0.1", 5000), SettingsViewModel.ResolvePairingEndpoint(unbound, lanEnabled: false, configuredPort: 6000));
        Assert.AreEqual(("127.0.0.1", 6000), SettingsViewModel.ResolvePairingEndpoint(unbound with { Port = 0 }, lanEnabled: false, configuredPort: 6000));
        Assert.AreEqual(("127.0.0.1", 47821), SettingsViewModel.ResolvePairingEndpoint(unbound with { Port = 0 }, lanEnabled: false, configuredPort: 0));
    }
}
