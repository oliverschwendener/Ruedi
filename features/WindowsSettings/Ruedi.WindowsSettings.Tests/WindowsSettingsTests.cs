using Ruedi.Core.Actions;
using Ruedi.Core.Search;
using Ruedi.WindowsSettings.Core;

namespace Ruedi.WindowsSettings.Tests;

public class WindowsSettingsTests
{
    private static readonly List<SearchResult> All = SettingsResults.FromPages(
    [
        Page("network-wifi", "Wi-Fi", "Network & internet", "wifi, wlan, wireless"),
        Page("bluetooth", "Bluetooth & devices", "Settings", "bluetooth, pair"),
        Page("colors", "Colors", "Personalization", "dark mode, accent color"),
        Page("display", "Display", "System", "monitor, resolution, brightness"),
        Page("appsfeatures", "Installed apps", "Apps", "uninstall, programs"),
    ]);

    private static LocalizedPage Page(string id, string title, string category, string keywords) =>
        new(new SettingsPage(id, SettingsCategory.System), title, category, TitleKeywordSearch.ParseKeywords(keywords));

    private static List<string> Titles(IEnumerable<SearchResult> results) => results.Select(static r => r.Title).ToList();

    [Fact]
    public void EmptyQuery_ListsEveryPage_Alphabetically()
    {
        Assert.Equal(
            ["Bluetooth & devices", "Colors", "Display", "Installed apps", "Wi-Fi"],
            Titles(SettingsResults.Search(All, " ")));
    }

    [Fact]
    public void Results_UseThePageIdAndShowTheCategory()
    {
        var wifi = All.Single(r => r.Title == "Wi-Fi");

        Assert.Equal("settings:network-wifi", wifi.Id);
        Assert.Equal("Network & internet", wifi.Subtitle);
        Assert.Equal(SettingsResults.IconKey, wifi.IconKey);
        Assert.Equal("ms-settings:network-wifi", SettingsResults.PageOf(wifi)!.Page.Uri);
    }

    [Theory]
    [InlineData("bluetooth", "Bluetooth & devices")]
    [InlineData("disp", "Display")]
    [InlineData("wifi", "Wi-Fi")]
    [InlineData("dark", "Colors")]
    [InlineData("mode", "Colors")]
    [InlineData("Dark Mode", "Colors")]
    [InlineData("uninstall", "Installed apps")]
    [InlineData("resolution", "Display")]
    public void Search_FindsPagesByTitleOrKeyword(string query, string expected)
    {
        Assert.Equal([expected], Titles(SettingsResults.Search(All, query)));
    }

    [Fact]
    public void Search_TitleMatchesComeBeforeKeywordMatches()
    {
        var results = Titles(SettingsResults.Search(All, "blue"));
        Assert.Equal(["Bluetooth & devices"], results);

        var all = SettingsResults.FromPages(
        [
            Page("display", "Display", "System", "monitor"),
            Page("nightlight", "Night light", "System", "display warmth"),
        ]);
        Assert.Equal(["Display", "Night light"], Titles(SettingsResults.Search(all, "display")));
    }

    [Fact]
    public void Search_OneLetter_MatchesTitlesOnly()
    {
        // "w" starts "wlan" and "wireless", but only the title "Wi-Fi" counts.
        Assert.Equal(["Wi-Fi"], Titles(SettingsResults.Search(All, "w")));
    }

    [Fact]
    public void Search_KeywordsNeedAWordPrefix_NotJustLetters()
    {
        Assert.Empty(SettingsResults.Search(All, "ninstal"));
    }

    [Fact]
    public void ParseKeywords_TrimsAndSkipsEmptyEntries()
    {
        Assert.Equal(["wifi", "wlan", "wireless"], TitleKeywordSearch.ParseKeywords(" wifi, wlan , ,wireless,"));
    }

    [Fact]
    public void Catalog_HasUniqueIds()
    {
        var ids = SettingsPage.All.Select(static p => p.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(SettingsPage.All, static p => Assert.True(SettingsActions.IsOpenable(p.Uri), p.Uri));
    }

    [Fact]
    public void Catalog_EveryPageHasATitleAndKeywords_InEveryLanguage()
    {
        var strings = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Strings.txt"))
            .Where(static line => line.Length > 0 && !line.StartsWith('#'))
            .Select(static line => line.Split('|'))
            .ToDictionary(static parts => parts[0], static parts => parts[1..]);

        var keys = SettingsPage.All
            .SelectMany(static p => new[] { p.TitleKey, p.KeywordsKey, p.CategoryKey })
            .Concat(SettingsActions.All.Select(static a => a.TitleKey))
            .Distinct();
        Assert.All(keys, key =>
        {
            Assert.True(strings.TryGetValue(key, out var texts), $"missing string {key}");
            Assert.All(texts!, text => Assert.False(string.IsNullOrWhiteSpace(text), $"empty translation of {key}"));
        });
    }

    [Theory]
    [InlineData("ms-settings:bluetooth", true)]
    [InlineData("MS-SETTINGS:display", true)]
    [InlineData("ms-settings:", false)]
    [InlineData("https://example.com/", false)]
    [InlineData(@"C:\Windows\System32\calc.exe", false)]
    public void IsOpenable_OnlySettingsLinks(string uri, bool expected)
    {
        Assert.Equal(expected, SettingsActions.IsOpenable(uri));
    }

    [Fact]
    public void Actions_OpenOnEnter_CopyLinkOnCtrlShiftC()
    {
        Assert.Equal([SettingsActions.Open, SettingsActions.CopyLink], SettingsActions.All);
        Assert.Equal(ActionEffect.Opens, SettingsActions.Open.Effect);
        Assert.Equal("Enter", SettingsActions.Open.Shortcut!.Value.ToString());
        Assert.Equal("Ctrl+Shift+C", SettingsActions.CopyLink.Shortcut!.Value.ToString());
    }

    // The action panel shows a glyph in front of every action; one without looks broken next to the others.
    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(SettingsActions.All, static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));
}
