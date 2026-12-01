namespace Ruedi.Core.Settings;

/// <summary>A rectangle in physical screen pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public bool Contains(int x, int y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
}

/// <summary>Where the user moved the launcher to: its top-left corner in physical screen pixels.</summary>
public sealed class LauncherPosition
{
    public int X { get; set; }

    public int Y { get; set; }
}

/// <summary>Where the launcher opens on a monitor.</summary>
public static class LauncherPlacement
{
    /// <summary>Distance from the top of the work area to the default position, as a share of its height.</summary>
    public const double DefaultTopShare = 0.18;

    /// <summary>
    /// The launcher's top-left corner on the monitor with the work area <paramref name="workArea"/>: where the user moved
    /// it to (<paramref name="moved"/>) if that is on this monitor, kept fully inside the work area (after a resolution
    /// change, say); otherwise centered horizontally in the upper part of the work area.
    /// </summary>
    public static (int X, int Y) Place(PixelRect workArea, int width, int height, LauncherPosition? moved)
    {
        if (moved is not null && workArea.Contains(moved.X, moved.Y))
        {
            return (Clamp(moved.X, workArea.X, workArea.X + workArea.Width - width),
                    Clamp(moved.Y, workArea.Y, workArea.Y + workArea.Height - height));
        }

        var x = workArea.X + ((workArea.Width - width) / 2);
        var y = workArea.Y + (int)(workArea.Height * DefaultTopShare);
        if (y + height > workArea.Y + workArea.Height)
        {
            y = workArea.Y + ((workArea.Height - height) / 2);
        }

        return (x, y);
    }

    // Like Math.Clamp, but a window larger than the area sticks to its start instead of throwing.
    private static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(value, max));
}
