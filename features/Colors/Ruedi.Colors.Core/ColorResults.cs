using System.Globalization;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Colors.Core;

/// <summary>Writes a color in each notation, the way CSS and design tools write it.</summary>
public static class ColorFormatter
{
    public static string Format(Color color, ColorFormat format)
    {
        switch (format)
        {
            case ColorFormat.Hex:
                var hex = $"#{color.R:x2}{color.G:x2}{color.B:x2}";
                return color.IsOpaque ? hex : hex + AlphaByte(color.A).ToString("x2", CultureInfo.InvariantCulture);
            case ColorFormat.Rgb:
                return color.IsOpaque
                    ? $"rgb({color.R}, {color.G}, {color.B})"
                    : $"rgba({color.R}, {color.G}, {color.B}, {Alpha(color.A)})";
            case ColorFormat.Hsl:
                var (h, s, l) = color.ToHsl();
                return color.IsOpaque
                    ? $"hsl({Degrees(h)}, {Percent(s)}, {Percent(l)})"
                    : $"hsla({Degrees(h)}, {Percent(s)}, {Percent(l)}, {Alpha(color.A)})";
            case ColorFormat.Hsv:
                var (hue, saturation, value) = color.ToHsv();
                return $"hsv({Degrees(hue)}, {Percent(saturation)}, {Percent(value)})";
            case ColorFormat.Cmyk:
            default:
                var (c, m, y, k) = color.ToCmyk();
                return $"cmyk({Percent(c)}, {Percent(m)}, {Percent(y)}, {Percent(k)})";
        }
    }

    /// <summary>The name shown next to a value: "HEX", "RGB", "HSL", "HSV / HSB", "CMYK".</summary>
    public static string Name(ColorFormat format) => format switch
    {
        ColorFormat.Hex => "HEX",
        ColorFormat.Rgb => "RGB",
        ColorFormat.Hsl => "HSL",
        ColorFormat.Hsv => "HSV / HSB",
        ColorFormat.Cmyk => "CMYK",
        _ => "CMYK",
    };

    private static int Degrees(double hue) => (int)Math.Round(hue, MidpointRounding.AwayFromZero) % 360;

    private static string Percent(double fraction) =>
        Math.Round(fraction * 100, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture) + "%";

    /// <summary>0.5 → "0.5", 0.333 → "0.33": at most two decimals, as CSS tools write it.</summary>
    private static string Alpha(double alpha) => Math.Round(alpha, 2).ToString("0.##", CultureInfo.InvariantCulture);

    private static byte AlphaByte(double alpha) => (byte)Math.Round(alpha * 255, MidpointRounding.AwayFromZero);
}

/// <summary>A color written in one notation, as one result shows it.</summary>
/// <param name="Value">What Enter copies: "rgb(255, 136, 0)".</param>
public sealed record ColorAnswer(Color Color, ColorFormat Format, string Value);

/// <summary>Turns a query that is a color into one result per notation, at the top of the list.</summary>
public static class ColorResults
{
    public const string ProviderId = "colors";

    /// <summary>The notations every color is shown in, in this order (the one it was typed in goes last).</summary>
    public static readonly IReadOnlyList<ColorFormat> Formats = Enum.GetValues<ColorFormat>();

    /// <summary>
    /// The color in <paramref name="query"/> in every notation, or nothing when the query isn't a color. The other
    /// notations come first (that's what a conversion is for), then the typed one, written cleanly ("#F80" →
    /// "#ff8800"). The answers rank above every title match (<see cref="SearchRanking.AnswerScore"/>) and are never
    /// favorites, since they only exist for this query.
    /// </summary>
    public static List<SearchResult> Search(string query)
    {
        if (string.IsNullOrWhiteSpace(query) || ColorParser.Parse(query) is not { } parsed)
        {
            return [];
        }

        var (color, typed) = parsed;
        return Formats
            .OrderBy(f => f == typed)
            .Select(format => new ColorAnswer(color, format, ColorFormatter.Format(color, format)))
            .Select(answer => new SearchResult(ProviderId, answer.Format.ToString(), answer.Value)
            {
                Subtitle = ColorFormatter.Name(answer.Format),
                IconKey = Swatch.IconKey(color),
                Data = answer,
                Score = SearchRanking.AnswerScore,
                CanBeFavorite = false,
            })
            .ToList();
    }

    public static ColorAnswer? AnswerOf(SearchResult result) => result.Data as ColorAnswer;
}

/// <summary>The actions a color value gets; the first one runs on Enter.</summary>
public static class ColorActions
{
    private const uint Enter = 0x0D;

    public static readonly ResultAction CopyValue = new(
        "copyValue", "Action_CopyValue", "", ActionEffect.Copies, new HotkeyGesture(HotkeyModifiers.None, Enter)); // Copy

    public static readonly IReadOnlyList<ResultAction> All = [CopyValue];
}
