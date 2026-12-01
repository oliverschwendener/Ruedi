using System.Globalization;
using Ruedi.Calculator.Core;
using Ruedi.Core.Search;

namespace Ruedi.Calculator.Tests;

public class CalculatorTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-CH");
    private static readonly CultureInfo GermanGermany = CultureInfo.GetCultureInfo("de-DE");

    [Theory]
    [InlineData("12*7", "84")]
    [InlineData("1+2*3", "7")]
    [InlineData("(1+2)*3", "9")]
    [InlineData("10/4", "2.5")]
    [InlineData("0.1+0.2", "0.3")]
    [InlineData("2^10", "1024")]
    [InlineData("2^3^2", "512")]
    [InlineData("-2^2", "-4")]
    [InlineData("2^-2", "0.25")]
    [InlineData("-3+5", "2")]
    [InlineData("3--2", "5")]
    [InlineData(" 12 × 7 ", "84")]
    [InlineData("84÷12", "7")]
    [InlineData("1/3", "0.3333333333")]
    [InlineData("2/3", "0.6666666667")]
    [InlineData(".5*4", "2")]
    [InlineData("1-1.5", "-0.5")]
    [InlineData("1000000*1000000", "1000000000000")]
    [InlineData("10 − 4", "6")] // the real minus sign
    [InlineData("3·4", "12")]
    [InlineData(" 1 + 2 ", "3")]
    [InlineData("+5+1", "6")]
    [InlineData("-(2*3)", "-6")]
    [InlineData("0.1*3", "0.3")]
    [InlineData("1.1*1.1", "1.21")]
    [InlineData("1+2-3*4/5^2", "2.52")]
    [InlineData("2*(3+(4-1)*2)", "18")]
    [InlineData("((((1+1))))", "2")]
    [InlineData("2^0", "1")]
    [InlineData("10^20", "100000000000000000000")]
    [InlineData("123456789*987654321", "121932631112635269")] // integers stay exact
    [InlineData("0.00000000005+0", "0.0000000001")] // half of the last decimal rounds away from zero
    [InlineData("0.00000000004+0", "0")]
    public void Evaluate_Calculations(string query, string expected) =>
        Assert.Equal(expected, Answer(query, English));

    [Theory]
    [InlineData("")]
    [InlineData("42")]
    [InlineData("-5")]
    [InlineData("(5)")]
    [InlineData("12*")]
    [InlineData("(1+2")]
    [InlineData("1+2)")]
    [InlineData("chrome")]
    [InlineData("12*7 apples")]
    [InlineData("1/0")]
    [InlineData("1..2+1")]
    [InlineData("1.2.3+1")]
    [InlineData("1,5*2")] // a comma isn't a decimal separator in English
    [InlineData("9^9^9")]
    [InlineData("99999999999999999999999999999*10")]
    [InlineData("1 2+3")] // a space inside a number
    [InlineData("0^-1")]
    [InlineData("0/0")]
    [InlineData("(-8)^0.5")] // no real square root
    [InlineData("10^30")] // above the largest decimal
    [InlineData("2^^3")]
    [InlineData("+")]
    [InlineData("*5")]
    [InlineData("()")]
    // Only arithmetic: no functions, variables, strings, comparisons or other operators.
    [InlineData("Sqrt(4)")]
    [InlineData("max(1,2)")]
    [InlineData("[x]+1")]
    [InlineData("x+1")]
    [InlineData("'a'+1")]
    [InlineData("true+1")]
    [InlineData("1==1")]
    [InlineData("1<2")]
    [InlineData("5%3")]
    [InlineData("2&3")]
    [InlineData("1e3*2")]
    [InlineData("1+2;3")]
    public void Evaluate_NotACalculation_IsNull(string query) =>
        Assert.Null(Calculation.Evaluate(query, English));

    [Fact]
    public void Evaluate_DeeplyNested_Works() =>
        Assert.Equal("2", Answer(new string('(', 200) + "1+1" + new string(')', 200), English));

    [Fact]
    public void Evaluate_TooLong_IsNull() =>
        Assert.Null(Calculation.Evaluate(string.Join('+', Enumerable.Repeat("1", Calculation.MaxLength)), English));

    [Fact]
    public void Evaluate_BeyondExactIntegers_IsApproximate()
    {
        // 99999999999² = 9999999999800000000001: too large for exact integers, so only the first 15 digits are right.
        var answer = Answer("99999999999*99999999999", English);

        Assert.NotNull(answer);
        Assert.Equal(22, answer.Length);
        Assert.StartsWith("999999999980000", answer, StringComparison.Ordinal);
    }

    [Fact]
    public void Evaluate_NonIntegerExponent_IsApproximate() =>
        Assert.Equal("1.4142135624", Answer("2^0.5", English));

    [Fact]
    public void Evaluate_PointOrComma_UnlessItGroupsThousands()
    {
        Assert.Equal("3", Answer("1,5*2", GermanGermany));
        Assert.Null(Calculation.Evaluate("1.000*2", GermanGermany)); // 1000 in Germany: not a decimal
        Assert.Equal("3", Answer("1,5*2", German)); // Switzerland groups with an apostrophe
        Assert.Equal("3", Answer("1.5*2", German));
    }

    [Fact]
    public void Format_UsesTheUsersDecimalSeparator_WithoutGrouping()
    {
        Assert.Equal("1234567,5", Calculation.Format(1234567.5m, GermanGermany));
        Assert.Equal("1234567.5", Calculation.Format(1234567.5m, English));
        Assert.Equal("2.5", Calculation.Format(2.5m, German)); // Swiss German writes a point
    }

    [Fact]
    public void Format_TinyNegative_IsZeroWithoutSign() =>
        Assert.Equal("0", Calculation.Format(-0.00000000001m, English));

    [Fact]
    public void Search_Calculation_IsOneTopRankedNonFavoriteAnswer()
    {
        var result = Assert.Single(CalculatorResults.Search(" 12*7 ", English));

        Assert.Equal("84", result.Title);
        Assert.Equal("12*7 =", result.Subtitle);
        Assert.Equal(SearchRanking.AnswerScore, result.Score);
        Assert.True(result.Score > SearchRanking.ExactScore);
        Assert.False(result.CanBeFavorite);
        Assert.Equal("calculator:answer", result.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("notepad")]
    [InlineData("7")]
    public void Search_NoCalculation_NoResults(string query) =>
        Assert.Empty(CalculatorResults.Search(query, English));

    [Fact]
    public void Actions_EnterCopiesTheAnswer_TheOtherTheWholeCalculation()
    {
        var answer = CalculatorResults.AnswerOf(CalculatorResults.Search("12*7", English)[0])!;

        Assert.Same(CalculatorActions.CopyAnswer, CalculatorActions.All[0]);
        Assert.Equal("84", CalculatorActions.TextFor(answer, CalculatorActions.CopyAnswer));
        Assert.Equal("12*7 = 84", CalculatorActions.TextFor(answer, CalculatorActions.CopyCalculation));
    }

    private static string? Answer(string query, CultureInfo culture) =>
        Calculation.Evaluate(query, culture) is { } value ? Calculation.Format(value, culture) : null;

    // The action panel shows a glyph in front of every action; one without looks broken next to the others.
    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(CalculatorActions.All, static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));
}
