using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

/// <summary>Uninstalling must remove the startup entries that FrameHub itself creates.</summary>
[TestClass]
public sealed class InstallerUninstallTests
{
    [TestMethod]
    public void Uninstall_RemovesTheElevatedStartupTaskAndTheRunValue()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "installer", "FrameHub.iss"))) root = root.Parent;
        Assert.IsNotNull(root);
        string script = File.ReadAllText(Path.Combine(root.FullName, "installer", "FrameHub.iss"));

        StringAssert.Contains(script, "Parameters: \"/delete /tn \"\"FrameHub\"\" /f\"");
        StringAssert.Contains(script, "ValueName: \"FrameHub\"; ValueType: none; Flags: dontcreatekey uninsdeletevalue");
    }
}
