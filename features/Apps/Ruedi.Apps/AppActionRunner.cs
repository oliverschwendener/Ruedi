using System.ComponentModel;
using System.Diagnostics;
using Ruedi.Apps.Core;
using Ruedi.Core.Actions;
using Ruedi.Platform;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Shell;

namespace Ruedi.Apps;

/// <summary>Executes the actions of app results. Must run on the UI thread (clipboard, properties dialog).</summary>
internal static class AppActionRunner
{
    private const int ErrorCancelled = 1223; // ERROR_CANCELLED: UAC prompt declined

    public static Task<ActionOutcome> RunAsync(ResultAction action, AppTarget app) => Task.FromResult(Run(action, app));

    private static ActionOutcome Run(ResultAction action, AppTarget app)
    {
        var path = app.HasFilePath ? app.TargetPath : null;
        try
        {
            return action switch
            {
                _ when action == AppActions.Open => AppLauncher.TryLaunch(app.Id) ? ActionOutcome.Launched : ActionOutcome.Failed,
                _ when action == AppActions.RunAsAdministrator && path is not null => RunAsAdministrator(path),
                _ when action == AppActions.ShowInExplorer && path is not null => ShowInExplorer(path),
                _ when action == AppActions.ShowProperties && path is not null => ShowProperties(path),
                _ when action == AppActions.CopyName => Copy(app.Name),
                _ when action == AppActions.CopyPath && path is not null => Copy(path),
                _ when action == AppActions.CopyAppId => Copy(app.Id),
                _ => ActionOutcome.Failed,
            };
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine($"Action {action.Id} failed for {app.Id}: {ex}");
            return ActionOutcome.Failed;
        }
    }

    /// <summary>
    /// Elevates the shortcut's target via the "runas" verb. The elevated process is created by the system
    /// (consent.exe / AppInfo), so it is never part of Ruedi's package.
    /// </summary>
    private static ActionOutcome RunAsAdministrator(string path)
    {
        Foreground.AllowAny();
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                Verb = "runas",
                WorkingDirectory = Path.GetDirectoryName(path) ?? string.Empty,
            });
            return ActionOutcome.Launched;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return ActionOutcome.Cancelled;
        }
    }

    /// <summary>Opens a File Explorer window with the file selected (like "Open file location").</summary>
    private static ActionOutcome ShowInExplorer(string path)
    {
        Foreground.AllowAny();
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        using var process = Process.Start(new ProcessStartInfo(explorer, $"/select,\"{path}\"") { UseShellExecute = false });
        return process is null ? ActionOutcome.Failed : ActionOutcome.Launched;
    }

    /// <summary>The standard file Properties dialog (what Alt+Enter shows in Explorer).</summary>
    private static ActionOutcome ShowProperties(string path) =>
        PInvoke.SHObjectProperties(HWND.Null, SHOP_TYPE.SHOP_FILEPATH, path, null)
            ? ActionOutcome.Launched
            : ActionOutcome.Failed;

    private static ActionOutcome Copy(string text)
    {
        ClipboardText.Set(text);
        return ActionOutcome.Copied;
    }
}
