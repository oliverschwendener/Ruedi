using Ruedi.Core.Search;

namespace Ruedi.Tests;

/// <summary>The one matching rule for everything with a title and keywords (settings pages, commands, scope entries).</summary>
public class TitleKeywordSearchTests
{
    private sealed record Item(string Title, params string[] Keywords);

    private static readonly Item[] Items =
    [
        new("Mein Gerät suchen", "find my device", "ortung"),
        new("Google durchsuchen", "google", "web", "internet"),
        new("Shut down", "power off", "turn off"),
        new("Lock"),
    ];

    private static List<string> Search(string query) =>
        TitleKeywordSearch.Search(Items, query, static i => i.Title, static i => i.Keywords).ConvertAll(static i => i.Title);

    [Fact]
    public void PartsOfWords_Match_ButBelowWordStarts()
    {
        // "suchen" starts a word of "Mein Gerät suchen" and sits inside "durchsuchen": both found, the word start first.
        Assert.Equal(["Mein Gerät suchen", "Google durchsuchen"], Search("suchen"));
    }

    [Fact]
    public void Titles_MatchFuzzy_LikeEveryTitleInRuedi() => Assert.Equal(["Lock"], Search("lck"));

    [Theory]
    [InlineData("power", "Shut down")]  // a keyword's start
    [InlineData("off", "Shut down")]    // the start of a later word of a keyword
    [InlineData("ortung", "Mein Gerät suchen")]
    public void Keywords_MatchByTheStartOfTheirWords(string query, string title) => Assert.Equal([title], Search(query));

    [Theory]
    [InlineData("wer")]   // inside "power": keywords only match at word starts
    [InlineData("ernet")] // inside the keyword "internet" (and in no title)
    public void Keywords_DontMatchInsideWords(string query) => Assert.Empty(Search(query));

    [Fact]
    public void TitleMatches_ComeBeforeKeywordMatches()
    {
        // "lo": "Lock" by title; nothing else has "lo" at a word start of its title or keywords.
        Assert.Equal(["Lock"], Search("lo"));
        // "internet": only a keyword of "Google durchsuchen", after any title match.
        Assert.Equal(["Google durchsuchen"], Search("internet"));
    }

    [Fact]
    public void OneLetter_MatchesTitlesOnly() => Assert.DoesNotContain("Google durchsuchen", Search("w"));

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void EmptyQuery_ListsEverything_Alphabetically(string query) =>
        Assert.Equal(["Google durchsuchen", "Lock", "Mein Gerät suchen", "Shut down"], Search(query));

    [Fact]
    public void ParseKeywords_TrimsAndDropsEmptyEntries() =>
        Assert.Equal(["exit", "close", "stop"], TitleKeywordSearch.ParseKeywords("exit, close , ,stop"));
}
