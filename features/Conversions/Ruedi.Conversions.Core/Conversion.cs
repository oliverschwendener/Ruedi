using System.Globalization;
using System.Text.RegularExpressions;
using Ruedi.Core.Text;
using UnitsNet;

namespace Ruedi.Conversions.Core;

/// <summary>A conversion and its answer, as one result shows them.</summary>
/// <param name="Amount">The number converted, as the user wrote it: "100".</param>
/// <param name="From">The unit converted from.</param>
/// <param name="Value">The answer, formatted: "100000".</param>
/// <param name="To">The unit converted to.</param>
public sealed record ConversionAnswer(string Amount, Unit From, string Value, Unit To)
{
    /// <summary>"100 km".</summary>
    public string Input => $"{Amount} {From.Symbol}";

    /// <summary>"100000 m".</summary>
    public string Output => $"{Value} {To.Symbol}";

    /// <summary>"100 km = 100000 m": the conversion as a whole, for the clipboard.</summary>
    public string Text => $"{Input} = {Output}";
}

/// <summary>
/// Reads "&lt;number&gt; &lt;unit&gt; in &lt;unit&gt;" ("100 km in m", "72 °F to °C", "5 Meilen nach km", "1 GiB → MB")
/// and converts it with UnitsNet. Units are found with <see cref="Units.Find"/>; numbers are read and written like the
/// user writes them (<see cref="UserNumbers"/>).
/// </summary>
public static partial class Conversion
{
    /// <summary>Decimal places an answer is rounded to.</summary>
    public const int MaxDecimals = 10;

    /// <summary>Longer input is no conversion.</summary>
    public const int MaxLength = 100;

    // "in" is also a unit (inches), so every keyword is tried as the split: "10 in in cm".
    [GeneratedRegex(@"(?<=\s)(?:in|to|into|as|nach)(?=\s)|->|→", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Keyword();

    // A number, then the unit, with or without a space between: "100 km", "100km", "-40 °C".
    [GeneratedRegex(@"^\s*([+\-−]?[0-9.,]+)\s*(\S.*?)\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Amount();

    /// <summary>
    /// The answer to <paramref name="query"/>, or null when it isn't a conversion: no number, an unknown unit, units of
    /// different quantities ("5 kg in m"), or a result out of range.
    /// </summary>
    public static ConversionAnswer? Convert(string query, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(culture);

        if (query.Length > MaxLength)
        {
            return null;
        }

        foreach (Match keyword in Keyword().Matches(query))
        {
            if (Convert(query[..keyword.Index], query[(keyword.Index + keyword.Length)..], culture) is { } answer)
            {
                return answer;
            }
        }

        return null;
    }

    private static ConversionAnswer? Convert(string source, string target, CultureInfo culture)
    {
        var amount = Amount().Match(source);
        if (!amount.Success
            || !UserNumbers.TryParse(amount.Groups[1].Value, culture, out var number)
            || Units.Find(amount.Groups[2].Value) is not { } from
            || Units.Find(target) is not { } to
            || from.Quantity != to.Quantity)
        {
            return null;
        }

        double converted;
        try
        {
            converted = UnitConverter.Convert((double)number, from.Value, to.Value);
        }
        catch (OverflowException)
        {
            return null; // UnitsNet computes data sizes in decimal
        }

        if (!double.IsFinite(converted) || Math.Abs(converted) >= (double)decimal.MaxValue)
        {
            return null;
        }

        return new ConversionAnswer(
            amount.Groups[1].Value.Replace('−', '-'),
            from,
            UserNumbers.Format((decimal)converted, culture, MaxDecimals),
            to);
    }
}
