using System.Globalization;
using Ruedi.Conversions.Core;
using Ruedi.Core.Search;

namespace Ruedi.Conversions.Tests;

public class ConversionTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo SwissGerman = CultureInfo.GetCultureInfo("de-CH");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    [Theory]
    // Length
    [InlineData("100 km in m", "100000 m")]
    [InlineData("100km in m", "100000 m")]
    [InlineData("1 mi in km", "1.609344 km")]
    [InlineData("12 in in cm", "30.48 cm")] // "in" is inches, then the keyword
    [InlineData("6 ft to m", "1.8288 m")]
    [InlineData("1 nautical mile in m", "1852 m")]
    [InlineData("5 Meilen nach km", "8.04672 km")]
    [InlineData("1 Zoll in mm", "25.4 mm")]
    [InlineData("1 m in µm", "1000000 µm")]
    // Mass
    [InlineData("1 kg in lb", "2.2046226218 lb")]
    [InlineData("1 lbs in g", "453.59237 g")]
    [InlineData("2 t in kg", "2000 kg")]
    [InlineData("16 oz in lb", "1 lb")]
    // Volume
    [InlineData("1 gal in l", "3.785411784 l")]
    [InlineData("2 L in ml", "2000 ml")]
    [InlineData("1 m3 in l", "1000 l")]
    [InlineData("5 dl in Liter", "0.5 l")]
    // Area
    [InlineData("1 ha in m²", "10000 m²")]
    [InlineData("1 km2 in ha", "100 ha")]
    [InlineData("1 acre in m2", "4046.8564224 m²")]
    // Temperature (offsets, not just factors)
    [InlineData("100 °C in °F", "212 °F")]
    [InlineData("-40 C in F", "-40 °F")]
    [InlineData("0 K in °C", "-273.15 °C")]
    [InlineData("72 fahrenheit to celsius", "22.2222222222 °C")]
    [InlineData("20 Grad Celsius in Grad Fahrenheit", "68 °F")]
    // Speed
    [InlineData("100 km/h in mph", "62.1371192237 mph")]
    [InlineData("10 m/s in kmh", "36 km/h")]
    [InlineData("1 knot in km/h", "1.852 km/h")]
    // Time
    [InlineData("90 min in h", "1.5 h")]
    [InlineData("1 week in hours", "168 h")]
    [InlineData("2 Tage in Stunden", "48 h")]
    [InlineData("1 d in s", "86400 s")]
    // Data
    [InlineData("1 GB in MB", "1000 MB")]
    [InlineData("1 GiB in MB", "1073.741824 MB")]
    [InlineData("1 KB in B", "1000 B")]
    [InlineData("100 Mbit in MB", "12.5 MB")]
    [InlineData("8 bit in B", "1 B")]
    // Keywords, spacing, case of names
    [InlineData("1 km to m", "1000 m")]
    [InlineData("1 km into m", "1000 m")]
    [InlineData("1 km as m", "1000 m")]
    [InlineData("1 km IN m", "1000 m")]
    [InlineData("1 km -> m", "1000 m")]
    [InlineData("1 km→m", "1000 m")]
    [InlineData("  1   KILOMETERS   in   m  ", "1000 m")]
    [InlineData("1 square  feet in m2", "0.09290304 m²")]
    [InlineData("1 km in km", "1 km")]
    [InlineData("0 m in km", "0 km")]
    [InlineData("-5 m in cm", "-500 cm")]
    [InlineData(".5 km in m", "500 m")]
    [InlineData("1 m in km", "0.001 km")]
    [InlineData("1 mm in km", "0.000001 km")]
    public void Convert_Conversions(string query, string expected) =>
        Assert.Equal(expected, Conversion.Convert(query, English)?.Output);

    [Theory]
    [InlineData("")]
    [InlineData("100 km")] // no target
    [InlineData("km in m")] // no number
    [InlineData("100 in m")] // a number and a target, but "in" is the keyword here, not inches
    [InlineData("100 km in")]
    [InlineData("100 km in parsecs")]
    [InlineData("100 furlongs in m")]
    [InlineData("5 kg in m")] // different quantities
    [InlineData("1 h in m")] // "m" is meters, never minutes
    [InlineData("1 GB in mb")] // symbols are case-sensitive: "mb" is nothing
    [InlineData("1,5 km in m")] // a comma isn't a decimal separator in English
    [InlineData("1.2.3 km in m")]
    [InlineData("1 2 km in m")]
    [InlineData("12*7 km in m")] // no arithmetic
    [InlineData("the matrix in 4k")]
    [InlineData("chrome")]
    [InlineData("1e300 km in m")]
    public void Convert_NotAConversion_IsNull(string query) =>
        Assert.Null(Conversion.Convert(query, English));

    [Fact]
    public void Convert_TooLong_IsNull() =>
        Assert.Null(Conversion.Convert("1 km in m" + new string(' ', Conversion.MaxLength), English));

    [Fact]
    public void Convert_HugeResult_IsNull() =>
        Assert.Null(Conversion.Convert("99999999999999999999999999 TB in bit", English));

    [Fact]
    public void Convert_NumbersInTheUsersFormat()
    {
        Assert.Equal("1,5 km", Conversion.Convert("1500 m in km", German)?.Output);
        Assert.Equal("1500 m", Conversion.Convert("1,5 km in m", German)?.Output);
        Assert.Null(Conversion.Convert("1.500 m in km", German)); // 1500 in Germany, not 1.5
        Assert.Equal("1.5 km", Conversion.Convert("1500 m in km", SwissGerman)?.Output);
        Assert.Equal("1500 m", Conversion.Convert("1,5 km in m", SwissGerman)?.Output);
    }

    [Fact]
    public void Answer_ShowsTheInputWithTheUnitsSymbol()
    {
        var answer = Conversion.Convert("100 kilometers in miles", English)!;

        Assert.Equal("100 km", answer.Input);
        Assert.Equal("62.1371192237 mi", answer.Output);
        Assert.Equal("100 km = 62.1371192237 mi", answer.Text);
    }

    [Fact]
    public void Units_EveryWayOfWritingAUnit_MeansOneUnit()
    {
        var symbols = Units.All.SelectMany(u => u.Symbols.Prepend(u.Symbol)).ToList();
        var names = Units.All.SelectMany(u => u.Names).ToList();

        Assert.Equal(symbols.Count, symbols.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(Units.All.Count, Units.All.Select(u => u.Value).Distinct().Count());
    }

    [Fact]
    public void Units_EveryUnitConvertsToEveryUnitOfItsQuantity()
    {
        foreach (var from in Units.All)
        {
            foreach (var to in Units.All.Where(u => u.Quantity == from.Quantity))
            {
                Assert.NotNull(Conversion.Convert($"1 {from.Symbol} in {to.Symbol}", English));
            }
        }
    }

    [Fact]
    public void Search_Conversion_IsOneTopRankedNonFavoriteAnswer()
    {
        var result = Assert.Single(ConversionResults.Search("100 km in m", English));

        Assert.Equal("100000 m", result.Title);
        Assert.Equal("100 km =", result.Subtitle);
        Assert.Equal(SearchRanking.AnswerScore, result.Score);
        Assert.False(result.CanBeFavorite);
        Assert.Equal("conversions:answer", result.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("notepad")]
    [InlineData("12*7")]
    public void Search_NoConversion_NoResults(string query) =>
        Assert.Empty(ConversionResults.Search(query, English));

    [Fact]
    public void Actions_EnterCopiesTheNumber_TheOtherTheWholeConversion()
    {
        var answer = ConversionResults.AnswerOf(ConversionResults.Search("100 km in m", English)[0])!;

        Assert.Same(ConversionActions.CopyValue, ConversionActions.All[0]);
        Assert.Equal("100000", ConversionActions.TextFor(answer, ConversionActions.CopyValue));
        Assert.Equal("100 km = 100000 m", ConversionActions.TextFor(answer, ConversionActions.CopyConversion));
    }

    // The action panel shows a glyph in front of every action; one without looks broken next to the others.
    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(ConversionActions.All, static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));
}
