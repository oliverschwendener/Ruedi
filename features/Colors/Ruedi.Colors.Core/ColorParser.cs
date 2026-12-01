using System.Globalization;
using System.Text.RegularExpressions;

namespace Ruedi.Colors.Core;

/// <summary>
/// Reads a color as typed into the search box, in CSS-like notation: hex (<c>#f80</c>, <c>#ff8800</c>,
/// <c>#ff880080</c>), <c>rgb()</c>/<c>rgba()</c>, <c>hsl()</c>/<c>hsla()</c>, <c>hsv()</c>/<c>hsb()</c> and
/// <c>cmyk()</c>, with commas or with spaces and a slash before the alpha (<c>rgb(255 136 0 / 50%)</c>). Numbers use
/// a dot as the decimal point, as in CSS, whatever the user's number format.
/// </summary>
public static partial class ColorParser
{
    /// <summary>The color <paramref name="text"/> describes and the notation it was in, or null if it isn't a color.</summary>
    public static (Color Color, ColorFormat Format)? Parse(string text)
    {
        var input = text.Trim();
        if (ParseHex(input) is { } hex)
        {
            return (hex, ColorFormat.Hex);
        }

        var match = FunctionPattern().Match(input);
        if (!match.Success)
        {
            return null;
        }

        var name = match.Groups["name"].Value.ToLowerInvariant();
        var args = ArgumentSeparator().Split(match.Groups["args"].Value.Trim());
        return name switch
        {
            "rgb" or "rgba" => ParseRgb(args) is { } rgb ? (rgb, ColorFormat.Rgb) : null,
            "hsl" or "hsla" => ParseHsl(args) is { } hsl ? (hsl, ColorFormat.Hsl) : null,
            "hsv" or "hsb" or "hsva" or "hsba" => ParseHsv(args) is { } hsv ? (hsv, ColorFormat.Hsv) : null,
            "cmyk" => ParseCmyk(args) is { } cmyk ? (cmyk, ColorFormat.Cmyk) : null,
            _ => null,
        };
    }

    /// <summary>
    /// "#f80", "#f808", "#ff8800", "#ff880080". Without "#" only 6 or 8 digits that mix numbers and letters
    /// ("ff8800"): "123456" is a number, and words like "facade" or "beef" aren't colors.
    /// </summary>
    private static Color? ParseHex(string input)
    {
        var hasHash = input.StartsWith('#');
        var digits = hasHash ? input[1..] : input;
        if (!HexDigits().IsMatch(digits))
        {
            return null;
        }

        if (!hasHash && (digits.Length is not (6 or 8) || !digits.Any(char.IsAsciiDigit) || !digits.Any(char.IsAsciiLetter)))
        {
            return null;
        }

        if (digits.Length is 3 or 4)
        {
            digits = string.Concat(digits.Select(static c => $"{c}{c}"));
        }

        var value = uint.Parse(digits, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return digits.Length == 8
            ? new Color((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), Math.Round((value & 0xFF) / 255.0, 2))
            : new Color((byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }

    // rgb(255, 136, 0), rgb(100%, 53%, 0%), rgba(255, 136, 0, 0.5), rgb(255 136 0 / 50%)
    private static Color? ParseRgb(string[] args)
    {
        if (args.Length is not (3 or 4)
            || Channel(args[0]) is not { } r || Channel(args[1]) is not { } g || Channel(args[2]) is not { } b
            || Alpha(args, 3) is not { } a)
        {
            return null;
        }

        return new Color(r, g, b, a);
    }

    // hsl(32, 100%, 50%), hsl(32deg 100% 50% / 0.5)
    private static Color? ParseHsl(string[] args) =>
        args.Length is 3 or 4 && Hue(args[0]) is { } h && Fraction(args[1]) is { } s && Fraction(args[2]) is { } l
        && Alpha(args, 3) is { } a
            ? Color.FromHsl(h, s, l, a)
            : null;

    // hsv(32, 100%, 100%), hsb(32 100% 100%)
    private static Color? ParseHsv(string[] args) =>
        args.Length is 3 or 4 && Hue(args[0]) is { } h && Fraction(args[1]) is { } s && Fraction(args[2]) is { } v
        && Alpha(args, 3) is { } a
            ? Color.FromHsv(h, s, v, a)
            : null;

    // cmyk(0%, 47%, 100%, 0%), cmyk(0 47 100 0)
    private static Color? ParseCmyk(string[] args) =>
        args.Length == 4 && Fraction(args[0]) is { } c && Fraction(args[1]) is { } m && Fraction(args[2]) is { } y
        && Fraction(args[3]) is { } k
            ? Color.FromCmyk(c, m, y, k)
            : null;

    /// <summary>"255" or "100%" → 0…255; anything outside that range isn't a color.</summary>
    private static byte? Channel(string arg)
    {
        if (Percent(arg) is { } percent)
        {
            return percent is >= 0 and <= 100 ? (byte)Math.Round(percent * 2.55, MidpointRounding.AwayFromZero) : null;
        }

        return Number(arg) is { } n && n is >= 0 and <= 255 ? (byte)Math.Round(n, MidpointRounding.AwayFromZero) : null;
    }

    /// <summary>"50%" or "50" → 0.5: saturation, lightness, value and CMYK parts, written either way.</summary>
    private static double? Fraction(string arg)
    {
        var value = Percent(arg) ?? Number(arg);
        return value is >= 0 and <= 100 ? value / 100 : null;
    }

    /// <summary>The alpha at <paramref name="index"/>: "0.5" or "50%"; 1 when there is none.</summary>
    private static double? Alpha(string[] args, int index)
    {
        if (args.Length <= index)
        {
            return 1;
        }

        var value = Percent(args[index]) is { } percent ? percent / 100 : Number(args[index]);
        return value is >= 0 and <= 1 ? value : null;
    }

    /// <summary>"32", "32deg" → degrees.</summary>
    private static double? Hue(string arg) =>
        Number(arg.EndsWith("deg", StringComparison.OrdinalIgnoreCase) ? arg[..^3] : arg);

    private static double? Percent(string arg) => arg.EndsWith('%') ? Number(arg[..^1]) : null;

    private static double? Number(string arg) =>
        double.TryParse(arg, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n)
            ? n
            : null;

    [GeneratedRegex(@"^(?<name>[a-z]+)\s*\(\s*(?<args>[^()]*)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex FunctionPattern();

    [GeneratedRegex(@"\s*[,/]\s*|\s+")]
    private static partial Regex ArgumentSeparator();

    [GeneratedRegex("^(?:[0-9a-fA-F]{3,4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$")]
    private static partial Regex HexDigits();
}
