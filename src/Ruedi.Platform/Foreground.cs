using Windows.Win32;

namespace Ruedi.Platform;

/// <summary>Lets the next app Ruedi starts come to the front (Windows otherwise keeps it behind).</summary>
public static class Foreground
{
    public static void AllowAny() => PInvoke.AllowSetForegroundWindow(PInvoke.ASFW_ANY);
}
