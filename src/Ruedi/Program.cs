using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace Ruedi;

/// <summary>
/// Custom entry point that keeps Ruedi single-instance: starting it again (from Start, a shortcut or
/// `winapp run`) redirects to the running instance, which simply shows the launcher.
/// </summary>
public static class Program
{
    private const string InstanceKey = "Ruedi.Launcher";

    [STAThread]
    private static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        if (RedirectToRunningInstance())
        {
            return 0;
        }

        Application.Start(_p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });

        return 0;
    }

    private static bool RedirectToRunningInstance()
    {
        var instance = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (instance.IsCurrent)
        {
            instance.Activated += (_, _) => (Application.Current as App)?.OnRedirectedActivation();
            return false;
        }

        var activationArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
        // Redirect on a worker thread; blocking the STA main thread on the async call could deadlock.
        Task.Run(() => instance.RedirectActivationToAsync(activationArgs).AsTask()).Wait();
        return true;
    }
}
