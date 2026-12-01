using System.Globalization;
using Ruedi.Core.Text;

namespace Ruedi.Tests;

public class UserNumbersTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly CultureInfo SwissGerman = CultureInfo.GetCultureInfo("de-CH");

    [Theory]
    [InlineData("12", 12)]
    [InlineData(" 12 ", 12)]
    [InlineData("1.5", 1.5)]
    [InlineData(".5", 0.5)]
    [InlineData("5.", 5)]
    [InlineData("-1.5", -1.5)]
    [InlineData("−2", -2)] // the real minus sign
    [InlineData("+3", 3)]
    public void TryParse_English(string text, double expected)
    {
        Assert.True(UserNumbers.TryParse(text, English, out var value));
        Assert.Equal((decimal)expected, value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(".")]
    [InlineData("1,5")] // groups thousands in English
    [InlineData("1,000")]
    [InlineData("1.2.3")]
    [InlineData("1 2")]
    [InlineData("1-2")]
    [InlineData("1e3")]
    [InlineData("12km")]
    public void TryParse_NotANumber(string text) =>
        Assert.False(UserNumbers.TryParse(text, English, out _));

    [Fact]
    public void TryParse_PointOrComma_UnlessItGroupsThousands()
    {
        Assert.True(UserNumbers.TryParse("1,5", German, out var comma));
        Assert.Equal(1.5m, comma);
        Assert.False(UserNumbers.TryParse("1.500", German, out _));
        Assert.True(UserNumbers.TryParse("1,5", SwissGerman, out var swissComma));
        Assert.True(UserNumbers.TryParse("1.5", SwissGerman, out var swissPoint));
        Assert.Equal(swissComma, swissPoint);
    }

    [Fact]
    public void Format_UsersSeparator_NoGrouping_RoundedWithoutTrailingZeros()
    {
        Assert.Equal("1234567,5", UserNumbers.Format(1234567.50m, German, 2));
        Assert.Equal("1234567.5", UserNumbers.Format(1234567.50m, English, 2));
        Assert.Equal("0.67", UserNumbers.Format(2m / 3, English, 2));
        Assert.Equal("1", UserNumbers.Format(0.995m, English, 2)); // half away from zero
        Assert.Equal("0", UserNumbers.Format(-0.001m, English, 2)); // no "-0"
        Assert.Equal("3", UserNumbers.Format(3.14m, English, 0));
    }
}
