using FrameHub.Core.Helpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class PhysicalMemoryTests
{
    [TestMethod]
    public void TryGetPhysicalMemory_ReportsAvailableWithinTotal()
    {
        Assert.IsTrue(NativeMethods.TryGetPhysicalMemory(out ulong total, out ulong available));

        Assert.IsTrue(total > 0);
        Assert.IsTrue(available > 0 && available <= total);
    }
}
