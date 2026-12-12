using System.Windows.Threading;
using FrameHub.App.Services;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FrameHub.Tests;

[TestClass]
public sealed class UiThreadDispatchTests
{
    [TestMethod]
    public void Post_OnTargetThread_RunsInline()
    {
        int ranOn = 0;

        UiThreadDispatch.Post(() => ranOn = Environment.CurrentManagedThreadId, Dispatcher.CurrentDispatcher);

        Assert.AreEqual(Environment.CurrentManagedThreadId, ranOn);
    }

    [TestMethod]
    public void Post_FromAnotherThread_RunsOnPreferredDispatcher()
    {
        using var ready = new ManualResetEventSlim();
        using var ran = new ManualResetEventSlim();
        Dispatcher? target = null;
        var uiThread = new Thread(() =>
        {
            target = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        });
        uiThread.SetApartmentState(ApartmentState.STA);
        uiThread.Start();
        Assert.IsTrue(ready.Wait(TimeSpan.FromSeconds(5)));

        try
        {
            int ranOn = 0;
            UiThreadDispatch.Post(() =>
            {
                ranOn = Environment.CurrentManagedThreadId;
                ran.Set();
            }, target);

            Assert.IsTrue(ran.Wait(TimeSpan.FromSeconds(5)));
            Assert.AreEqual(uiThread.ManagedThreadId, ranOn);
        }
        finally
        {
            target!.InvokeShutdown();
            Assert.IsTrue(uiThread.Join(TimeSpan.FromSeconds(5)));
        }
    }
}
