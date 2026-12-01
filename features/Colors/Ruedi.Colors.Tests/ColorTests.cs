using Ruedi.Colors.Core;
using Ruedi.Core.Actions;
using Ruedi.Core.Search;

namespace Ruedi.Colors.Tests;

public class ColorTests
{
    private static readonly Color Orange = new(255, 136, 0);

    // ----- Reading -----

    [Theory]
    [InlineData("#ff8800")]
    [InlineData("#FF8800")]
    [InlineData("#f80")]
    [InlineData("  #ff8800  ")]
    [InlineData("ff8800")] // without "#": digits and letters mixed
    public void Hex_IsRead(string text) => Assert.Equal((Orange, ColorFormat.Hex), ColorParser.Parse(text));

    [Theory]
    [InlineData("#ff880080", 0.5)]
    [InlineData("#f808", 0.53)]
    [InlineData("ff8800ff", 1.0)]
    public void Hex_WithAlpha_IsRead(string text, double alpha) =>
        Assert.Equal(Orange with { A = alpha }, ColorParser.Parse(text)?.Color);

    [Theory]
    [InlineData("rgb(255, 136, 0)")]
    [InlineData("RGB(255,136,0)")]
    [InlineData("rgb(255 136 0)")]
    [InlineData("rgb(100%, 53.3%, 0%)")]
    public void Rgb_IsRead(string text) => Assert.Equal((Orange, ColorFormat.Rgb), ColorParser.Parse(text));

    [Theory]
    [InlineData("rgba(255, 136, 0, 0.5)")]
    [InlineData("rgb(255 136 0 / 50%)")]
    [InlineData("rgba(255, 136, 0, 50%)")]
    public void Rgb_WithAlpha_IsRead(string text) => Assert.Equal(Orange with { A = 0.5 }, ColorParser.Parse(text)?.Color);

    [Theory]
    [InlineData("hsl(32, 100%, 50%)", ColorFormat.Hsl)]
    [InlineData("hsl(32deg 100% 50%)", ColorFormat.Hsl)]
    [InlineData("hsla(32, 100%, 50%, 1)", ColorFormat.Hsl)]
    [InlineData("hsv(32, 100%, 100%)", ColorFormat.Hsv)]
    [InlineData("hsb(32 100 100)", ColorFormat.Hsv)]
    [InlineData("cmyk(0%, 47%, 100%, 0%)", ColorFormat.Cmyk)]
    [InlineData("cmyk(0 47 100 0)", ColorFormat.Cmyk)]
    public void OtherNotations_AreRead_AsTheSameColor(string text, ColorFormat format)
    {
        var parsed = ColorParser.Parse(text);
        Assert.Equal(format, parsed?.Format);
        // HSL/HSV/CMYK round to whole degrees and percents: within one step of 255.
        Assert.InRange(parsed!.Value.Color.R, 254, 255);
        Assert.InRange(parsed.Value.Color.G, 135, 137);
        Assert.Equal(0, parsed.Value.Color.B);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("123456")]          // a number, not a color
    [InlineData("facade")]          // a word that happens to be hex
    [InlineData("beef")]
    [InlineData("abc")]             // short hex needs "#"
    [InlineData("#ff880")]          // 3, 4, 6 or 8 digits only
    [InlineData("#gg8800")]
    [InlineData("rgb(256, 0, 0)")]  // out of range
    [InlineData("rgb(255, 0)")]     // too few values
    [InlineData("rgba(255, 0, 0, 2)")]
    [InlineData("hsl(32, 120%, 50%)")]
    [InlineData("cmyk(0, 0, 0)")]
    [InlineData("rgb(255, 136, 0")] // unfinished
    [InlineData("lab(50 20 30)")]   // not supported
    public void NonColors_AreNotRead(string text) => Assert.Null(ColorParser.Parse(text));

    // ----- Converting and writing -----

    [Theory]
    [InlineData(ColorFormat.Hex, "#ff8800")]
    [InlineData(ColorFormat.Rgb, "rgb(255, 136, 0)")]
    [InlineData(ColorFormat.Hsl, "hsl(32, 100%, 50%)")]
    [InlineData(ColorFormat.Hsv, "hsv(32, 100%, 100%)")]
    [InlineData(ColorFormat.Cmyk, "cmyk(0%, 47%, 100%, 0%)")]
    public void Orange_IsWritten(ColorFormat format, string expected) =>
        Assert.Equal(expected, ColorFormatter.Format(Orange, format));

    [Theory]
    [InlineData(ColorFormat.Hex, "#ff880080")]
    [InlineData(ColorFormat.Rgb, "rgba(255, 136, 0, 0.5)")]
    [InlineData(ColorFormat.Hsl, "hsla(32, 100%, 50%, 0.5)")]
    [InlineData(ColorFormat.Hsv, "hsv(32, 100%, 100%)")] // no alpha in HSV or CMYK
    public void Alpha_IsWritten_WhereTheNotationHasIt(ColorFormat format, string expected) =>
        Assert.Equal(expected, ColorFormatter.Format(Orange with { A = 0.5 }, format));

    [Theory]
    [InlineData(0, 0, 0, "hsl(0, 0%, 0%)", "cmyk(0%, 0%, 0%, 100%)")]
    [InlineData(255, 255, 255, "hsl(0, 0%, 100%)", "cmyk(0%, 0%, 0%, 0%)")]
    [InlineData(128, 128, 128, "hsl(0, 0%, 50%)", "cmyk(0%, 0%, 0%, 50%)")]
    [InlineData(0, 0, 255, "hsl(240, 100%, 50%)", "cmyk(100%, 100%, 0%, 0%)")]
    [InlineData(255, 0, 128, "hsl(330, 100%, 50%)", "cmyk(0%, 100%, 50%, 0%)")]
    public void Grays_AndHuesAllAround_AreWritten(byte r, byte g, byte b, string hsl, string cmyk)
    {
        Assert.Equal(hsl, ColorFormatter.Format(new Color(r, g, b), ColorFormat.Hsl));
        Assert.Equal(cmyk, ColorFormatter.Format(new Color(r, g, b), ColorFormat.Cmyk));
    }

    [Theory]
    [InlineData(18, 52, 86)]
    [InlineData(200, 10, 250)]
    [InlineData(1, 2, 3)]
    public void Hex_RoundTrips_Exactly(byte r, byte g, byte b)
    {
        var color = new Color(r, g, b);
        Assert.Equal(color, ColorParser.Parse(ColorFormatter.Format(color, ColorFormat.Hex))?.Color);
        Assert.Equal(color, ColorParser.Parse(ColorFormatter.Format(color, ColorFormat.Rgb))?.Color);
    }

    // ----- Results -----

    [Fact]
    public void Results_ShowEveryNotation_TheTypedOneLast_AtTheTop_NeverFavorites()
    {
        var results = ColorResults.Search("#F80");

        Assert.Equal(
            ["rgb(255, 136, 0)", "hsl(32, 100%, 50%)", "hsv(32, 100%, 100%)", "cmyk(0%, 47%, 100%, 0%)", "#ff8800"],
            results.Select(static r => r.Title));
        Assert.Equal(["RGB", "HSL", "HSV / HSB", "CMYK", "HEX"], results.Select(static r => r.Subtitle));
        Assert.All(results, static r =>
        {
            Assert.Equal(SearchRanking.AnswerScore, r.Score);
            Assert.False(r.CanBeFavorite);
            Assert.Equal("#ff8800ff", r.IconKey);
        });
    }

    [Fact]
    public void NonColors_GiveNoResults() => Assert.Empty(ColorResults.Search("photoshop"));

    [Fact]
    public void Enter_CopiesTheValue()
    {
        Assert.Equal([ColorActions.CopyValue], ColorActions.All);
        Assert.Equal(ActionEffect.Copies, ColorActions.CopyValue.Effect);
        Assert.Equal(0x0Du, ColorActions.CopyValue.Shortcut?.VirtualKey);
    }

    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(ColorActions.All, static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));

    // ----- Swatch -----

    [Fact]
    public void SwatchKey_CarriesTheColor()
    {
        var color = Orange with { A = 128 / 255.0 };
        Assert.Equal("#ff880080", Swatch.IconKey(color));
        Assert.Equal(color, Swatch.ColorOf("#ff880080"));
        Assert.Null(Swatch.ColorOf("calculator"));
    }

    [Fact]
    public void Swatch_IsTheColorInside_TransparentAtTheCorners()
    {
        var icon = Swatch.Render(Orange, 32);
        Assert.Equal((32, 32, 32 * 32 * 4), (icon.Width, icon.Height, icon.Bgra.Length));

        byte[] Pixel(int x, int y) => icon.Bgra[(((y * 32) + x) * 4)..((((y * 32) + x) * 4) + 4)];
        Assert.Equal([0, 136, 255, 255], Pixel(16, 16)); // BGRA: the color itself in the middle
        Assert.Equal([0, 0, 0, 0], Pixel(0, 0));          // nothing in the corner
    }

    [Fact]
    public void Swatch_ShowsTheCheckerboard_ThroughATransparentColor()
    {
        var icon = Swatch.Render(new Color(0, 0, 0, 0), 32);
        var middle = ((16 * 32) + 16) * 4;
        Assert.True(icon.Bgra[middle] > 100, "a fully transparent color shows the checkerboard, not black");
    }

    [Fact]
    public void Texts_ExistInEveryLanguage()
    {
        var strings = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Strings.txt"))
            .Where(static line => line.Length > 0 && !line.StartsWith('#'))
            .Select(static line => line.Split('|'))
            .ToDictionary(static parts => parts[0], static parts => parts[1..]);

        Assert.All(
            ColorActions.All.Select(static a => a.TitleKey).Append("Source").Append("Description"),
            key =>
            {
                Assert.True(strings.TryGetValue(key, out var texts), $"missing string {key}");
                Assert.All(texts!, text => Assert.False(string.IsNullOrWhiteSpace(text), $"empty translation of {key}"));
            });
    }
}
