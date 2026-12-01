using Ruedi.Core.Search;

namespace Ruedi.Tests;

public class SearchRankingTests
{
    private static readonly string[] Apps =
    [
        "Visual Studio Code",
        "Visual Studio 2026",
        "Adobe Photoshop CC 2026",
        "PowerShell",
        "Windows PowerShell ISE",
        "Notepad",
        "Notepad++",
        "Microsoft Edge",
        "Code Writer",
        "Calculator",
    ];

    private static List<string> Search(string query) => SearchRanking.Filter(Apps, query, static s => s);

    [Fact]
    public void EmptyQuery_ReturnsAllAlphabetically()
    {
        var result = Search("  ");
        Assert.Equal(Apps.Length, result.Count);
        Assert.Equal(Apps.Order(StringComparer.CurrentCultureIgnoreCase), result);
    }

    [Fact]
    public void ExactMatch_RanksFirst()
    {
        Assert.Equal("Notepad", Search("notepad")[0]);
    }

    [Fact]
    public void PrefixMatch_BeatsLaterWordMatch()
    {
        var result = Search("code");
        Assert.Equal("Code Writer", result[0]);
        Assert.Equal("Visual Studio Code", result[1]);
    }

    [Fact]
    public void IsCaseInsensitive()
    {
        Assert.Equal(Search("photoshop"), Search("PHOTOSHOP"));
        Assert.Equal("Adobe Photoshop CC 2026", Search("PhotoShop")[0]);
    }

    [Fact]
    public void Acronym_MatchesWordInitials()
    {
        Assert.Equal("Visual Studio Code", Search("vsc")[0]);
    }

    [Fact]
    public void Acronym_UsesCamelCaseBoundaries()
    {
        Assert.Contains("PowerShell", Search("ps"));
    }

    [Fact]
    public void MultipleTokens_MatchWordsInAnyOrder()
    {
        var result = Search("code vis");
        Assert.Equal("Visual Studio Code", result[0]);
    }

    [Fact]
    public void Substring_MatchesInsideWords()
    {
        Assert.Contains("Calculator", Search("cula"));
    }

    [Fact]
    public void LooseFuzzy_MatchesSubsequence_ButRanksBelowSubstring()
    {
        var score = SearchRanking.Score("msedge", "Microsoft Edge", FuzzyMatching.Loose);
        Assert.True(score > 0 && score < SearchRanking.SubstringScore - 99, $"score {score}");
    }

    [Fact]
    public void LooseFuzzy_RejectsScatteredMatches()
    {
        Assert.Equal(0, SearchRanking.Score("calc", "VLC media player - reset preferences and cache files", FuzzyMatching.Loose));
    }

    [Fact]
    public void NonMatchingItems_AreExcluded()
    {
        Assert.Empty(Search("zzzz"));
    }

    [Fact]
    public void Ties_AreOrderedAlphabetically()
    {
        var result = Search("visual");
        Assert.Equal(["Visual Studio 2026", "Visual Studio Code"], result);
    }

    [Fact]
    public void Tiers_AreOrdered()
    {
        Assert.True(SearchRanking.Score("notepad", "Notepad") > SearchRanking.Score("note", "Notepad"));
        Assert.True(SearchRanking.Score("note", "Notepad") > SearchRanking.Score("shell", "Windows PowerShell ISE"));
        Assert.True(SearchRanking.Score("studio", "Visual Studio Code") > SearchRanking.Score("vsc", "Visual Studio Code"));
        Assert.True(SearchRanking.Score("vsc", "Visual Studio Code") > SearchRanking.Score("tudi", "Visual Studio Code"));
    }

    [Theory]
    [InlineData("Visual Studio Code", new[] { "visual", "studio", "code" })]
    [InlineData("PowerShell", new[] { "power", "shell" })]
    [InlineData("Adobe Photoshop CC 2026", new[] { "adobe", "photoshop", "cc", "2026" })]
    [InlineData("Notepad++", new[] { "notepad" })]
    public void SplitWords_HandlesSeparatorsAndCamelCase(string name, string[] expected)
    {
        Assert.Equal(expected, SearchRanking.SplitWords(name));
    }

    [Theory]
    [InlineData(FuzzyMatching.Strict)]
    [InlineData(FuzzyMatching.Loose)]
    public void ManyAlikeWords_AreRejectedQuickly(FuzzyMatching fuzziness)
    {
        // Every word starts like the query, but its last letter matches nowhere: trying every way to split the letters
        // across the words took exponential time (seconds for a long bookmark title, on every keystroke).
        var name = string.Join(' ', Enumerable.Repeat("aaaa", 26));
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        Assert.Equal(0, SearchRanking.Score("aaaaaaaaaaaz", name, fuzziness));
        Assert.True(stopwatch.ElapsedMilliseconds < 500, $"took {stopwatch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void EqualNames_ScoreAlike_HoweverTheyWereMade()
    {
        // Names are prepared once and remembered per string instance: an equal string built elsewhere scores the same.
        var literal = "Visual Studio Code";
        var built = string.Concat("Visual ", "Studio", " Code");
        Assert.NotSame(literal, built);
        Assert.Equal(SearchRanking.Score("vsc", literal), SearchRanking.Score("vsc", built));
        Assert.Equal(SearchRanking.Highlights("vsc", literal), SearchRanking.Highlights("vsc", built));
    }

    [Fact]
    public void NullNames_MatchNothing_InsteadOfThrowing()
    {
        // Titles are non-nullable, but one from a buggy source must not take the whole search down.
        string name = null!;
        Assert.Equal(0, SearchRanking.Score("a", name));
        Assert.Empty(SearchRanking.Highlights("a", name));
        List<string> items = ["x"];
        Assert.Empty(SearchRanking.Filter(items, "x", static _ => (string)null!));
    }
}
