using System.Windows.Threading;

namespace FrameHub.App.Services;

/// <summary>
/// Single owner of UI-thread marshaling for view updates that may arrive on ThreadPool or
/// Companion request threads. The action is posted to <paramref name="preferred"/> (normally the
/// dispatcher captured by the owner at construction), or to the application dispatcher when the
/// preferred one is gone. It runs inline on the target thread itself, or when there is no UI: no
/// dispatcher, or one whose thread ended without ever shutting down (headless). Once a UI dispatcher
/// is shutting down, a call from another thread is dropped: running it there would touch WPF
/// objects from the wrong thread.
/// </summary>
internal static class UiThreadDispatch
{
    public static void Post(Action action, Dispatcher? preferred = null)
    {
        Dispatcher? application = System.Windows.Application.Current?.Dispatcher;
        Dispatcher? target = IsAlive(preferred) ? preferred : IsAlive(application) ? application : null;

        if (preferred?.CheckAccess() == true || target?.CheckAccess() == true)
        {
            action();
        }
        else if (target is not null)
        {
            target.BeginInvoke(action);
        }
        else if (!IsShutDownElsewhere(preferred) && !IsShutDownElsewhere(application))
        {
            action();
        }
    }

    private static bool IsAlive(Dispatcher? dispatcher) =>
        dispatcher is { HasShutdownStarted: false } && dispatcher.Thread.IsAlive;

    private static bool IsShutDownElsewhere(Dispatcher? dispatcher) =>
        dispatcher is { HasShutdownStarted: true } && !dispatcher.CheckAccess();
}
