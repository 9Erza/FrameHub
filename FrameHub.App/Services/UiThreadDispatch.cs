using System.Windows.Threading;

namespace FrameHub.App.Services;

/// <summary>
/// Single owner of UI-thread marshaling for callbacks that may arrive on ThreadPool or
/// Companion request threads. The action is posted to <paramref name="preferred"/> (normally the
/// dispatcher captured by the owner at construction), or to the application dispatcher when the
/// preferred one is gone. When no live dispatcher can accept it, or the caller is already on the
/// target thread, the action runs inline so that a state transition is never silently dropped.
/// </summary>
internal static class UiThreadDispatch
{
    public static void Post(Action action, Dispatcher? preferred = null)
    {
        Dispatcher? target = IsAlive(preferred) ? preferred : System.Windows.Application.Current?.Dispatcher;
        if (target is null || !TryBeginInvoke(target, action))
        {
            action();
        }
    }

    private static bool IsAlive(Dispatcher? dispatcher)
    {
        if (dispatcher is null || !dispatcher.Thread.IsAlive) return false;
        return !dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished;
    }

    private static bool TryBeginInvoke(Dispatcher target, Action action)
    {
        if (target.CheckAccess() || !IsAlive(target)) return false;

        try
        {
            target.BeginInvoke(action);
            return true;
        }
        catch (InvalidOperationException)
        {
            // Dispatcher was shut down between the liveness check and the post.
            return false;
        }
    }
}
