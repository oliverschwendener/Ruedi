using System.Text.Json;
using Ruedi.Bookmarks.Core;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Input;
using Ruedi.Core.Search;

namespace Ruedi.Bookmarks.Tests;

public class BookmarksTests
{
    // Shape of a Chromium "Bookmarks" file (Edge, Chrome, Brave), trimmed to what matters.
    private const string File = """
        {
          "checksum": "0",
          "roots": {
            "bookmark_bar": {
              "name": "Favorites bar", "type": "folder",
              "children": [
                { "name": "GitHub", "type": "url", "url": "https://github.com/" },
                { "name": "Dev", "type": "folder", "children": [
                  { "name": "Microsoft Learn", "type": "url", "url": "https://learn.microsoft.com/en-us/" },
                  { "name": "  ", "type": "url", "url": "https://example.com/untitled" },
                  { "name": "Nested", "type": "folder", "children": [
                    { "name": "Rust docs", "type": "url", "url": "https://doc.rust-lang.org/std/" }
                  ] }
                ] },
                { "name": "Bookmarklet", "type": "url", "url": "javascript:alert(1)" },
                { "name": "Flags", "type": "url", "url": "edge://flags" },
                { "name": "Local file", "type": "url", "url": "file:///C:/Windows/System32/calc.exe" }
              ]
            },
            "other": { "name": "Other favorites", "type": "folder", "children": [
              { "name": "Hacker News", "type": "url", "url": "http://news.ycombinator.com/" }
            ] },
            "synced": { "name": "Mobile favorites", "type": "folder", "children": [] }
          },
          "version": 1
        }
        """;

    private static List<Bookmark> Parsed => BookmarkParser.Parse(File, "edge");

    [Fact]
    public void Parse_FindsBookmarksInAllRootsAndFolders_InBrowserOrder()
    {
        Assert.Equal(
            ["GitHub", "Microsoft Learn", "https://example.com/untitled", "Rust docs", "Hacker News"],
            Parsed.Select(static b => b.Title));
        Assert.All(Parsed, static b => Assert.Equal("edge", b.BrowserId));
    }

    [Fact]
    public void Parse_SkipsBookmarkletsInternalPagesAndFiles()
    {
        // Opening those through the shell would run script or programs, not show a web page.
        Assert.DoesNotContain(Parsed, static b => !b.Url.StartsWith("http", StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_UntitledBookmark_UsesItsUrl()
    {
        Assert.Contains(Parsed, static b => b.Title == "https://example.com/untitled");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "roots": [] }""")]
    [InlineData("""{ "roots": { "bookmark_bar": { "type": "folder" } } }""")]
    [InlineData("[]")]
    public void Parse_UnexpectedShapes_GiveNoBookmarks(string json)
    {
        Assert.Empty(BookmarkParser.Parse(json, "chrome"));
    }

    [Fact]
    public void Parse_InvalidJson_Throws()
    {
        Assert.ThrowsAny<JsonException>(() => BookmarkParser.Parse("{ not json", "chrome"));
    }

    [Fact]
    public void Browsers_AreTheCommonChromiumOnes_WithUniqueIds()
    {
        Assert.Equal(["edge", "chrome", "brave", "vivaldi", "opera", "operaGx"], ChromiumBrowser.All.Select(static b => b.Id));
        Assert.Equal(ChromiumBrowser.All.Count, ChromiumBrowser.All.Select(static b => b.DataFolder).Distinct().Count());
    }

    [Theory]
    [InlineData("brave", @"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data", ProfileLayout.UserData)]
    [InlineData("vivaldi", @"%LOCALAPPDATA%\Vivaldi\User Data", ProfileLayout.UserData)]
    [InlineData("opera", @"%APPDATA%\Opera Software\Opera Stable", ProfileLayout.Opera)]
    [InlineData("operaGx", @"%APPDATA%\Opera Software\Opera GX Stable", ProfileLayout.Opera)]
    public void Browsers_KnowWhereTheirProfilesAre(string id, string dataFolder, ProfileLayout layout)
    {
        var browser = ChromiumBrowser.All.Single(b => b.Id == id);
        Assert.Equal(dataFolder, browser.DataFolder);
        Assert.Equal(layout, browser.Layout);
    }

    [Fact]
    public void Browsers_OperaAndOperaGx_FindTheirOwnExecutable()
    {
        // Both register "opera.exe" under App Paths, so the per-user install path tells them apart.
        var opera = ChromiumBrowser.All.Single(static b => b.Id == "opera");
        var gx = ChromiumBrowser.All.Single(static b => b.Id == "operaGx");
        Assert.NotEqual(opera.ExecutableFallback, gx.ExecutableFallback);
    }

    private static Func<string, IEnumerable<string>> Folders(Dictionary<string, string[]> tree) =>
        folder => tree.TryGetValue(folder, out var children) ? children : [];

    [Fact]
    public void UserDataLayout_LooksInEveryProfileFolder()
    {
        var chrome = ChromiumBrowser.All.Single(static b => b.Id == "chrome");
        var files = chrome.BookmarkFileCandidates(@"C:\UD", Folders(new()
        {
            [@"C:\UD"] = [@"C:\UD\Profile 1", @"C:\UD\Default", @"C:\UD\Crashpad"],
        }));

        // Every subfolder is a candidate (the caller keeps those that exist), in a stable order.
        Assert.Equal([@"C:\UD\Crashpad\Bookmarks", @"C:\UD\Default\Bookmarks", @"C:\UD\Profile 1\Bookmarks"], files);
    }

    [Fact]
    public void OperaLayout_LooksInTheDataFolderAndSideProfiles()
    {
        var opera = ChromiumBrowser.All.Single(static b => b.Id == "opera");
        var files = opera.BookmarkFileCandidates(@"C:\OS", Folders(new()
        {
            [@"C:\OS"] = [@"C:\OS\Default", @"C:\OS\_side_profiles"],
            [@"C:\OS\_side_profiles"] = [@"C:\OS\_side_profiles\Work"],
        }));

        Assert.Equal([@"C:\OS\Bookmarks", @"C:\OS\_side_profiles\Work\Bookmarks"], files);
    }

    [Fact]
    public void OperaLayout_WithoutSideProfiles_HasOnlyTheMainProfile()
    {
        var gx = ChromiumBrowser.All.Single(static b => b.Id == "operaGx");
        Assert.Equal([@"C:\GX\Bookmarks"], gx.BookmarkFileCandidates(@"C:\GX", Folders(new())));
    }

    [Fact]
    public void Results_AreOnePerUrl_FirstBrowserWins_Alphabetical()
    {
        var results = BookmarkResults.FromBookmarks(
        [
            new("Zed", "https://zed.dev/", "edge"),
            new("GitHub", "https://github.com/", "edge"),
            new("GitHub (Brave copy)", "https://github.com/", "brave"),
            new("Brave Search", "https://search.brave.com/", "brave"),
        ]);

        Assert.Equal(["Brave Search", "GitHub", "Zed"], results.Select(static r => r.Title));
        var github = results.Single(static r => r.Title == "GitHub");
        Assert.Equal("bookmarks:https://github.com/", github.Id);
        Assert.Equal("edge", github.IconKey);
        Assert.Equal("github.com", github.Subtitle);
    }

    [Theory]
    [InlineData("https://www.github.com/oliver", "github.com")]
    [InlineData("https://learn.microsoft.com/en-us/", "learn.microsoft.com")]
    [InlineData("not a url", null)]
    public void HostOf_IsShortAndDropsWww(string url, string? expected)
    {
        Assert.Equal(expected, BookmarkResults.HostOf(url));
    }

    [Fact]
    public void Search_MatchesTitlesFirst_ThenUrls()
    {
        var all = BookmarkResults.FromBookmarks(Parsed);

        Assert.Equal(["Rust docs"], BookmarkResults.Search(all, "rust").Select(static r => r.Title));
        // "learn" is in a title; "ycombinator" only in a URL.
        Assert.Equal(["Microsoft Learn"], BookmarkResults.Search(all, "learn").Select(static r => r.Title));
        Assert.Equal(["Hacker News"], BookmarkResults.Search(all, "ycombinator").Select(static r => r.Title));
        Assert.Equal(all, BookmarkResults.Search(all, " "));
    }

    [Fact]
    public void Search_UrlMatchesComeAfterTitleMatches()
    {
        var all = BookmarkResults.FromBookmarks(
        [
            new("Docs", "https://github.com/docs", "edge"),
            new("GitHub", "https://github.com/", "edge"),
        ]);

        Assert.Equal(["GitHub", "Docs"], BookmarkResults.Search(all, "github").Select(static r => r.Title));
    }

    [Fact]
    public void Actions_OpenOnEnter_CopyUrlOnCtrlShiftC_AndFavoritesWork()
    {
        var actions = LauncherActions.Compose(BookmarkActions.All, isFavorite: false);
        Assert.Equal(
            [BookmarkActions.Open, LauncherActions.AddToFavorites, BookmarkActions.CopyUrl, BookmarkActions.CopyTitle, LauncherActions.Hide],
            actions);

        Assert.Equal(
            LauncherCommand.Run(BookmarkActions.Open),
            LauncherKeyMap.ForSearchBox(new HotkeyGesture(HotkeyModifiers.None, 0x0D), () => actions));
        Assert.Equal(
            LauncherCommand.Run(BookmarkActions.CopyUrl),
            LauncherKeyMap.ForSearchBox(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'), () => actions));
        Assert.True(ActionPolicy.HidesLauncherFirst(BookmarkActions.Open));
        Assert.False(ActionPolicy.HidesLauncherFirst(BookmarkActions.CopyUrl));
    }

    [Theory]
    [InlineData("https://github.com/", true)]
    [InlineData("http://news.ycombinator.com/", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("chrome://settings", false)]
    [InlineData("github.com", false)]
    public void IsOpenable_OnlyWebPages(string url, bool expected)
    {
        Assert.Equal(expected, BookmarkParser.IsOpenable(url));
    }

    // The action panel shows a glyph in front of every action; one without looks broken next to the others.
    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(BookmarkActions.All, static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));
}
