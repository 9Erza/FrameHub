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

    [TestMethod]
    public void Post_AfterDispatcherShutdown_DoesNotRunOnTheCallingThread()
    {
        Dispatcher target = OwnedByAnotherThread(dispatcher => dispatcher.InvokeShutdown());
        bool ran = false;

        UiThreadDispatch.Post(() => ran = true, target);

        Assert.IsFalse(ran, "A view update must never run off the UI thread.");
    }

    [TestMethod]
    public void Post_OnTheDispatcherThreadDuringShutdown_StillRunsInline()
    {
        bool ran = false;
        var uiThread = new Thread(() =>
        {
            Dispatcher own = Dispatcher.CurrentDispatcher;
            own.InvokeShutdown();
            UiThreadDispatch.Post(() => ran = true, own);
        });
        uiThread.SetApartmentState(ApartmentState.STA);
        uiThread.Start();

        Assert.IsTrue(uiThread.Join(TimeSpan.FromSeconds(5)));
        Assert.IsTrue(ran);
    }

    [TestMethod]
    public void Post_WithAnAbandonedDispatcher_RunsInline()
    {
        Dispatcher target = OwnedByAnotherThread(_ => { });
        bool ran = false;

        UiThreadDispatch.Post(() => ran = true, target);

        Assert.IsTrue(ran);
    }

    private static Dispatcher OwnedByAnotherThread(Action<Dispatcher> beforeThreadEnds)
    {
        Dispatcher? dispatcher = null;
        var uiThread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            beforeThreadEnds(dispatcher);
        });
        uiThread.SetApartmentState(ApartmentState.STA);
        uiThread.Start();
        Assert.IsTrue(uiThread.Join(TimeSpan.FromSeconds(5)));
        return dispatcher!;
    }
}
