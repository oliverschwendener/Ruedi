using System.Globalization;
using System.Text;
using NCalc;
using NCalc.Exceptions;
using Ruedi.Core.Text;

namespace Ruedi.Calculator.Core;

/// <summary>
/// Evaluates arithmetic typed into the search box with NCalc: numbers, <c>+ - * / ^</c> (also <c>×</c>, <c>·</c>,
/// <c>÷</c> and <c>−</c>), parentheses and signs. Decimals are written with a point or a comma, whichever the user's
/// number format doesn't group thousands with: "1,5" is 1.5 in Germany and Switzerland, while "1,000" in the US or
/// "1.000" in Germany is no calculation at all rather than a wrong one. Anything else — a plain number, a word, an
/// expression that isn't finished yet — is not a calculation, so the launcher shows nothing for it.
/// </summary>
/// <remarks>
/// NCalc evaluates far more than arithmetic (functions, variables, strings, comparisons), so only the characters above
/// reach it, translated to its syntax (<c>^</c> is NCalc's XOR; its power is <c>**</c>). Integers are exact up to
/// <see cref="long.MaxValue"/>; anything with a fraction, a division or a power, and larger integers, is computed in
/// floating point and rounded to <see cref="MaxDecimals"/> decimals, so 0.1 * 3 is still 0.3. NCalc's own decimal mode
/// isn't used: it truncates fractional powers (2 ** 0.5 = 1) and takes forever on huge ones (9 ** 9 ** 9).
/// </remarks>
public static class Calculation
{
    /// <summary>Decimal places a result is rounded to: enough for any everyday answer, and 1/3 ends somewhere.</summary>
    public const int MaxDecimals = 10;

    /// <summary>Longer input is no calculation; keeps a pasted wall of text (or parentheses) away from the parser.</summary>
    public const int MaxLength = 500;

    private const ExpressionOptions Options =
        ExpressionOptions.NoCache // every keystroke is a new expression: nothing worth caching
        | ExpressionOptions.LongAsDefault
        | ExpressionOptions.OverflowProtection; // an integer overflow throws instead of wrapping around

    /// <summary>
    /// The value of <paramref name="query"/>, or null when it isn't a calculation: it needs at least one operator
    /// between two operands, so a plain number ("42", "-5") isn't one. Also null for an invalid or incomplete
    /// expression ("12*", "(1+2"), division by zero and results out of range.
    /// </summary>
    public static decimal? Evaluate(string query, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(culture);

        if (query.Length > MaxLength || ToNCalc(query, culture.NumberFormat) is not { } expression)
        {
            return null;
        }

        try
        {
            return EvaluateNCalc(expression) ?? EvaluateNCalc(AsFloatingPoint(expression));
        }
        catch (Exception ex) when (ex is NCalcException or ArithmeticException or InvalidCastException or FormatException)
        {
            return null;
        }
    }

    /// <summary>
    /// <paramref name="value"/> as the user writes numbers (<see cref="UserNumbers.Format"/>), with at most
    /// <see cref="MaxDecimals"/> decimals.
    /// </summary>
    public static string Format(decimal value, CultureInfo culture) => UserNumbers.Format(value, culture, MaxDecimals);

    /// <summary>
    /// The value of an NCalc expression. Null when integers overflowed (then try <see cref="AsFloatingPoint"/>);
    /// throws <see cref="FormatException"/> when it's no calculation or its value isn't a finite decimal.
    /// </summary>
    private static decimal? EvaluateNCalc(string text)
    {
        var expression = new Expression(text, Options); // NCalc reads numbers culture-independently: "1.5"
        object? value;
        try
        {
            value = expression.Evaluate();
        }
        catch (OverflowException)
        {
            return null;
        }

        if (IsPlainNumber(expression.LogicalExpression))
        {
            throw new FormatException("A number, not a calculation");
        }

        return value switch
        {
            int i => i,
            long l => l,
            decimal d => d,
            double d when double.IsFinite(d) => (decimal)d, // throws OverflowException beyond decimal's range
            _ => throw new FormatException($"Not a finite number: {value}"),
        };
    }

    /// <summary>"-5", "(5)" and "--5" are numbers, not calculations; "-(2*3)" is one.</summary>
    private static bool IsPlainNumber(LogicalExpression? expression) => expression switch
    {
        ValueExpression => true,
        UnaryExpression unary => IsPlainNumber(unary.Expression),
        _ => false,
    };

    /// <summary>
    /// <paramref name="query"/> in NCalc's syntax, or null when it contains anything but numbers, the arithmetic
    /// operators, parentheses and spaces.
    /// </summary>
    private static string? ToNCalc(string query, NumberFormatInfo format)
    {
        var text = new StringBuilder(query.Length + 8);
        foreach (var c in query)
        {
            switch (c)
            {
                case >= '0' and <= '9' or '+' or '-' or '*' or '/' or '(' or ')' or ' ':
                    text.Append(c);
                    break;
                case '×' or '·':
                    text.Append('*');
                    break;
                case '÷':
                    text.Append('/');
                    break;
                case '−': // U+2212, the real minus sign
                    text.Append('-');
                    break;
                case '^':
                    text.Append("**");
                    break;
                case '.' or ',' when UserNumbers.IsDecimalSeparator(c, format):
                    text.Append('.');
                    break;
                default:
                    return null; // letters, brackets, quotes, other operators, a thousands separator, …
            }
        }

        return text.ToString();
    }

    /// <summary>Every integer as a floating-point number ("12" → "12.0"), for results beyond exact integers.</summary>
    private static string AsFloatingPoint(string expression)
    {
        var text = new StringBuilder(expression.Length * 2);
        for (var i = 0; i < expression.Length; i++)
        {
            text.Append(expression[i]);
            var endsNumber = char.IsAsciiDigit(expression[i]) && (i + 1 == expression.Length || !IsNumberChar(expression[i + 1]));
            if (endsNumber && !NumberHasPoint(expression, i))
            {
                text.Append(".0");
            }
        }

        return text.ToString();

        static bool IsNumberChar(char c) => char.IsAsciiDigit(c) || c == '.';

        static bool NumberHasPoint(string s, int end)
        {
            for (var i = end; i >= 0 && IsNumberChar(s[i]); i--)
            {
                if (s[i] == '.')
                {
                    return true;
                }
            }

            return false;
        }
    }
}
