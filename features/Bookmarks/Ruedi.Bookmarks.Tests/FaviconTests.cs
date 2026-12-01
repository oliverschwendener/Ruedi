using Ruedi.Bookmarks.Core;

namespace Ruedi.Bookmarks.Tests;

public class FaviconTests
{
    private static byte[] Image(byte id) => [0x89, 0x50, 0x4E, 0x47, id];

    [Fact]
    public void Find_ExactPage_ThenAnotherPageOfTheSite_ThenNothing()
    {
        var index = FaviconIndex.Build(
        [
            new("https://github.com/login", 1, 16, Image(1)),
            new("https://github.com/", 2, 16, Image(2)),
            new("https://www.example.com/some/long/page", 3, 16, Image(3)),
        ]);

        Assert.Equal(Image(1), index.Find("https://github.com/login"));
        // Never visited: the site's start page (shortest address) gives the icon.
        Assert.Equal(Image(2), index.Find("https://github.com/oliverschwendener/Ruedi"));
        // "www." doesn't matter for the site.
        Assert.Equal(Image(3), index.Find("https://example.com/"));
        Assert.Null(index.Find("https://gitlab.com/"));
        Assert.Null(index.Find("not a url"));
    }

    [Fact]
    public void Find_PicksTheLargestImageUpToMaxSize()
    {
        var index = FaviconIndex.Build(
        [
            new("https://a.test/", 1, 16, Image(16)),
            new("https://a.test/", 1, 32, Image(32)),
            new("https://a.test/", 1, 512, Image(255)),
            new("https://b.test/", 2, 1024, Image(4)),
            new("https://b.test/", 2, 512, Image(5)),
        ]);

        Assert.Equal(Image(32), index.Find("https://a.test/"));
        Assert.Equal(Image(5), index.Find("https://b.test/")); // only big ones: the smallest of them
    }

    [Fact]
    public void Build_SkipsEmptyImages() =>
        Assert.Null(FaviconIndex.Build([new("https://a.test/", 1, 16, [])]).Find("https://a.test/"));

    [Fact]
    public void Empty_FindsNothing() => Assert.Null(FaviconIndex.Empty.Find("https://github.com/"));

    [Fact]
    public void FaviconKey_DependsOnTheImageOnly()
    {
        Assert.Equal(BookmarkIcons.FaviconKey(Image(1)), BookmarkIcons.FaviconKey(Image(1)));
        Assert.NotEqual(BookmarkIcons.FaviconKey(Image(1)), BookmarkIcons.FaviconKey(Image(2)));
        Assert.StartsWith(BookmarkIcons.FaviconKeyPrefix, BookmarkIcons.FaviconKey(Image(1)), StringComparison.Ordinal);
        Assert.DoesNotContain(ChromiumBrowser.All, b => b.Id.StartsWith(BookmarkIcons.FaviconKeyPrefix, StringComparison.Ordinal));
    }

    [Fact]
    public void Result_ShowsTheFavicon_ElseTheBrowser()
    {
        var key = BookmarkIcons.FaviconKey(Image(1));

        Assert.Equal(key, BookmarkResults.ToResult(new Bookmark("GitHub", "https://github.com/", "edge") { FaviconKey = key }).IconKey);
        Assert.Equal("edge", BookmarkResults.ToResult(new Bookmark("GitHub", "https://github.com/", "edge")).IconKey);
    }
}
