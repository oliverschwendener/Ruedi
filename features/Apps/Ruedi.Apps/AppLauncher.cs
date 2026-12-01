using System.Diagnostics;
using Ruedi.Platform;

namespace Ruedi.Apps;

internal static class AppLauncher
{
    /// <summary>
    /// Starts an app from shell:AppsFolder. The request is handed to the running shell (explorer.exe),
    /// exactly like clicking the entry in Start: this works for classic and packaged apps alike and the
    /// launched app is not a child of Ruedi's MSIX package.
    /// </summary>
    public static bool TryLaunch(string appId)
    {
        try
        {
            Foreground.AllowAny();
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var process = Process.Start(new ProcessStartInfo(explorer, $"\"shell:AppsFolder\\{appId}\"")
            {
                UseShellExecute = false,
            });
            return process is not null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Debug.WriteLine($"Launch failed for {appId}: {ex}");
            return false;
        }
    }
}
