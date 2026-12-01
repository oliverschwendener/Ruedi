using System.Globalization;
using Ruedi.Core.Imaging;

namespace Ruedi.Colors.Core;

/// <summary>
/// A color result's icon: a rounded square filled with the color, over a checkerboard where it's see-through, with a
/// thin gray outline so white and black still show on a light or a dark launcher.
/// </summary>
public static class Swatch
{
    /// <summary>The icon key carries the color itself ("#ff880080"), so every color gets its own swatch.</summary>
    public static string IconKey(Color color) =>
        $"#{color.R:x2}{color.G:x2}{color.B:x2}{(byte)Math.Round(color.A * 255, MidpointRounding.AwayFromZero):x2}";

    /// <summary>The color an <see cref="IconKey"/> stands for, or null if it isn't one.</summary>
    public static Color? ColorOf(string iconKey)
    {
        if (iconKey.Length != 9 || iconKey[0] != '#'
            || !uint.TryParse(iconKey.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        return new Color((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (value & 0xFF) / 255.0);
    }

    /// <summary>The swatch, <paramref name="size"/> pixels square, as premultiplied BGRA.</summary>
    public static IconPixels Render(Color color, int size)
    {
        var pixels = new byte[size * size * 4];
        var inset = size / 10.0;               // a little air around it, like other icons have
        var radius = size / 5.0;
        var outline = Math.Max(1.0, size / 28.0);
        var check = Math.Max(2, size / 6);     // checkerboard square

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                // Coverage of the rounded square at this pixel's center (anti-aliased edge).
                var distance = RoundedSquareDistance(x + 0.5, y + 0.5, inset, size - inset, radius);
                var coverage = Math.Clamp(0.5 - distance, 0, 1);
                if (coverage == 0)
                {
                    continue;
                }

                // Checkerboard behind the color, then the color over it.
                var light = ((x / check) + (y / check)) % 2 == 0;
                var background = light ? 0.86 : 0.62;
                var (r, g, b) = (Blend(color.R / 255.0, background, color.A), Blend(color.G / 255.0, background, color.A), Blend(color.B / 255.0, background, color.A));

                // The outline: a gray ring just inside the edge.
                var ring = Math.Clamp(outline + 0.5 + distance, 0, 1);
                (r, g, b) = (Mix(r, 0.5, ring * 0.6), Mix(g, 0.5, ring * 0.6), Mix(b, 0.5, ring * 0.6));

                var i = ((y * size) + x) * 4;
                pixels[i] = Byte(b * coverage);
                pixels[i + 1] = Byte(g * coverage);
                pixels[i + 2] = Byte(r * coverage);
                pixels[i + 3] = Byte(coverage);
            }
        }

        return new IconPixels(size, size, pixels);
    }

    /// <summary>Signed distance from (x, y) to the edge of the rounded square: negative inside.</summary>
    private static double RoundedSquareDistance(double x, double y, double min, double max, double radius)
    {
        var center = (min + max) / 2;
        var half = ((max - min) / 2) - radius;
        var dx = Math.Abs(x - center) - half;
        var dy = Math.Abs(y - center) - half;
        var outside = Math.Sqrt((Math.Max(dx, 0) * Math.Max(dx, 0)) + (Math.Max(dy, 0) * Math.Max(dy, 0)));
        return outside + Math.Min(Math.Max(dx, dy), 0) - radius;
    }

    private static double Blend(double color, double background, double alpha) => (color * alpha) + (background * (1 - alpha));

    private static double Mix(double value, double other, double amount) => (value * (1 - amount)) + (other * amount);

    private static byte Byte(double value) => (byte)Math.Clamp(Math.Round(value * 255), 0, 255);
}
