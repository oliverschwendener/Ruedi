using System.Globalization;

namespace Ruedi.Core.Text;

/// <summary>
/// Numbers as users type them into the search box and expect them back: a point or a comma as decimal separator,
/// whichever their number format doesn't group thousands with ("1,5" is 1.5 in Germany and Switzerland, "1,000" in the
/// US is no number rather than a wrong one), and no thousands separators at all, so a copied result can be typed in
/// again.
/// </summary>
public static class UserNumbers
{
    /// <summary>Whether <paramref name="c"/> is a decimal separator in <paramref name="format"/>.</summary>
    public static bool IsDecimalSeparator(char c, NumberFormatInfo format)
    {
        ArgumentNullException.ThrowIfNull(format);
        var text = c.ToString();
        return text == format.NumberDecimalSeparator || (c is '.' or ',' && text != format.NumberGroupSeparator);
    }

    /// <summary>
    /// Parses an optional sign, digits and at most one decimal separator ("12", "-1,5", ".5"); nothing else, not even
    /// spaces inside.
    /// </summary>
    public static bool TryParse(string text, CultureInfo culture, out decimal value)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(culture);

        value = 0;
        var s = text.Trim();
        var invariant = new char[s.Length];
        var digits = 0;
        var hasSeparator = false;
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (char.IsAsciiDigit(c))
            {
                digits++;
                invariant[i] = c;
            }
            else if (i == 0 && c is '+' or '-' or '−')
            {
                invariant[i] = c == '+' ? '+' : '-';
            }
            else if (!hasSeparator && IsDecimalSeparator(c, culture.NumberFormat))
            {
                hasSeparator = true;
                invariant[i] = '.';
            }
            else
            {
                return false;
            }
        }

        return digits > 0 && decimal.TryParse(
            invariant, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// <paramref name="value"/> with the user's decimal separator, no thousands separators, at most
    /// <paramref name="maxDecimals"/> decimals (half away from zero) and no trailing zeros.
    /// </summary>
    public static string Format(decimal value, CultureInfo culture, int maxDecimals)
    {
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDecimals);

        var rounded = Math.Round(value, maxDecimals, MidpointRounding.AwayFromZero);
        if (rounded == 0)
        {
            rounded = 0m; // no "-0"
        }

        return rounded.ToString("0." + new string('#', maxDecimals), culture);
    }
}
