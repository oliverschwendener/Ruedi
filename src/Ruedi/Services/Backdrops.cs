using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Ruedi.Core.Settings;

namespace Ruedi.Services;

internal static class Backdrops
{
    /// <summary>
    /// Applies the chosen system backdrop. With <see cref="WindowBackdrop.None"/> the window shows
    /// <paramref name="solidBackground"/> (an element filled with a theme-aware solid brush) instead.
    /// </summary>
    public static void Apply(Window window, WindowBackdrop backdrop, UIElement solidBackground)
    {
        window.SystemBackdrop = backdrop switch
        {
            WindowBackdrop.Mica => new MicaBackdrop { Kind = MicaKind.Base },
            WindowBackdrop.MicaAlt => new MicaBackdrop { Kind = MicaKind.BaseAlt },
            WindowBackdrop.Acrylic => new DesktopAcrylicBackdrop(),
            WindowBackdrop.None => null,
            _ => null,
        };
        solidBackground.Visibility = backdrop == WindowBackdrop.None ? Visibility.Visible : Visibility.Collapsed;
    }
}
