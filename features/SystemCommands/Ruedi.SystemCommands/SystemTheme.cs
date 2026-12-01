using Microsoft.Win32;
using Ruedi.SystemCommands.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Ruedi.SystemCommands;

/// <summary>
/// The Windows theme (Settings → Personalization → Colors → "Choose your mode"): two per-user registry values, one
/// for apps and one for Windows itself (taskbar, Start). Switching sets both, like choosing "Dark" or "Light" there.
/// </summary>
internal static class SystemTheme
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string AppsUseLightTheme = "AppsUseLightTheme";
    private const string SystemUsesLightTheme = "SystemUsesLightTheme";

    /// <summary>The apps' theme: what the user sees in most windows, and what the theme commands switch.</summary>
    public static AppTheme Current()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Personalize);
        return key?.GetValue(AppsUseLightTheme) switch
        {
            int light => light == 0 ? AppTheme.Dark : AppTheme.Light,
            _ => AppTheme.Unknown,
        };
    }

    public static void Set(AppTheme theme)
    {
        var light = theme == AppTheme.Light ? 1 : 0;
        using (var key = Registry.CurrentUser.CreateSubKey(Personalize))
        {
            key.SetValue(AppsUseLightTheme, light, RegistryValueKind.DWord);
            key.SetValue(SystemUsesLightTheme, light, RegistryValueKind.DWord);
        }

        // Apps and the taskbar re-read the values when told so, as the Settings app does. In the background: a
        // broadcast waits for every top-level window (up to the timeout for each hung one).
        _ = Task.Run(Broadcast);
    }

    private static unsafe void Broadcast()
    {
        fixed (char* area = "ImmersiveColorSet")
        {
            PInvoke.SendMessageTimeout(
                HWND.HWND_BROADCAST,
                PInvoke.WM_SETTINGCHANGE,
                default,
                (LPARAM)(nint)area,
                SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_ABORTIFHUNG,
                500,
                null);
        }
    }
}
