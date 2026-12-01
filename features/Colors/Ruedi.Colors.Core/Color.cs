namespace Ruedi.Colors.Core;

/// <summary>The color notations Ruedi reads and writes.</summary>
public enum ColorFormat
{
    /// <summary>#ff8800, #ff880080 with alpha.</summary>
    Hex,

    /// <summary>rgb(255, 136, 0), rgba(255, 136, 0, 0.5) with alpha.</summary>
    Rgb,

    /// <summary>hsl(32, 100%, 50%), hsla(…) with alpha.</summary>
    Hsl,

    /// <summary>hsv(32, 100%, 100%), also called HSB; no alpha.</summary>
    Hsv,

    /// <summary>cmyk(0%, 47%, 100%, 0%): naive conversion, without a color profile; no alpha.</summary>
    Cmyk,
}

/// <summary>An sRGB color with opacity: the common ground every notation converts through.</summary>
/// <param name="A">Opacity from 0 (transparent) to 1 (opaque).</param>
public readonly record struct Color(byte R, byte G, byte B, double A = 1)
{
    public bool IsOpaque => A >= 1;

    /// <summary>Hue in degrees [0, 360), saturation and lightness in [0, 1].</summary>
    public (double H, double S, double L) ToHsl()
    {
        var (r, g, b) = (R / 255.0, G / 255.0, B / 255.0);
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2;
        var d = max - min;
        if (d == 0)
        {
            return (0, 0, l);
        }

        var s = d / (1 - Math.Abs((2 * l) - 1));
        return (Hue(r, g, b, max, d), s, l);
    }

    /// <summary>Hue in degrees [0, 360), saturation and value in [0, 1].</summary>
    public (double H, double S, double V) ToHsv()
    {
        var (r, g, b) = (R / 255.0, G / 255.0, B / 255.0);
        var max = Math.Max(r, Math.Max(g, b));
        var d = max - Math.Min(r, Math.Min(g, b));
        return (d == 0 ? 0 : Hue(r, g, b, max, d), max == 0 ? 0 : d / max, max);
    }

    /// <summary>Cyan, magenta, yellow and key (black), each in [0, 1].</summary>
    public (double C, double M, double Y, double K) ToCmyk()
    {
        var (r, g, b) = (R / 255.0, G / 255.0, B / 255.0);
        var k = 1 - Math.Max(r, Math.Max(g, b));
        if (k >= 1)
        {
            return (0, 0, 0, 1);
        }

        return ((1 - r - k) / (1 - k), (1 - g - k) / (1 - k), (1 - b - k) / (1 - k), k);
    }

    /// <param name="h">Hue in degrees, any value (wraps around).</param>
    /// <param name="s">Saturation in [0, 1].</param>
    /// <param name="l">Lightness in [0, 1].</param>
    public static Color FromHsl(double h, double s, double l, double a = 1)
    {
        var c = (1 - Math.Abs((2 * l) - 1)) * s;
        return FromChroma(h, c, l - (c / 2), a);
    }

    /// <param name="h">Hue in degrees, any value (wraps around).</param>
    /// <param name="s">Saturation in [0, 1].</param>
    /// <param name="v">Value (brightness) in [0, 1].</param>
    public static Color FromHsv(double h, double s, double v, double a = 1)
    {
        var c = v * s;
        return FromChroma(h, c, v - c, a);
    }

    /// <summary>Each of cyan, magenta, yellow and key in [0, 1].</summary>
    public static Color FromCmyk(double c, double m, double y, double k) =>
        new(Channel((1 - c) * (1 - k)), Channel((1 - m) * (1 - k)), Channel((1 - y) * (1 - k)));

    private static double Hue(double r, double g, double b, double max, double d)
    {
        var h = max == r ? ((g - b) / d) % 6
            : max == g ? ((b - r) / d) + 2
            : ((r - g) / d) + 4;
        h *= 60;
        return h < 0 ? h + 360 : h;
    }

    private static Color FromChroma(double h, double c, double m, double a)
    {
        h = ((h % 360) + 360) % 360;
        var x = c * (1 - Math.Abs(((h / 60) % 2) - 1));
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0.0),
            1 => (x, c, 0.0),
            2 => (0.0, c, x),
            3 => (0.0, x, c),
            4 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return new Color(Channel(r + m), Channel(g + m), Channel(b + m), a);
    }

    private static byte Channel(double value) => (byte)Math.Clamp(Math.Round(value * 255, MidpointRounding.AwayFromZero), 0, 255);
}
