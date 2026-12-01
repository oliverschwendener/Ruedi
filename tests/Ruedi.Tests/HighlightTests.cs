using Ruedi.Core.Search;

namespace Ruedi.Tests;

/// <summary>Which characters made a title or keyword match: what the result list highlights.</summary>
public class HighlightTests
{
    /// <summary>The highlighted parts of <paramref name="name"/>, in order.</summary>
    private static List<string> Marked(string query, string name) =>
        SearchRanking.Highlights(query, name).Select(s => name.Substring(s.Start, s.Length)).ToList();

    [Theory]
    [InlineData("notepad", "Notepad", "Notepad")]                       // exact, in the name's own spelling
    [InlineData("note", "Notepad", "Note")]                             // start
    [InlineData("code", "Visual Studio Code", "Code")]                  // a later word's start
    [InlineData("suchen", "Mein Gerät suchen", "suchen")]
    [InlineData("suchen", "Google durchsuchen", "suchen")]              // part of a word
    public void OneConnectedPart(string query, string name, string marked) => Assert.Equal([marked], Marked(query, name));

    [Fact]
    public void EveryQueryWord_MarksTheWordItStarts() =>
        Assert.Equal(["Vis", "Code"], Marked("code vis", "Visual Studio Code"));

    [Fact]
    public void Initials_MarkTheFirstLetters()
    {
        Assert.Equal(["P", "S"], Marked("ps", "PowerShell"));
        Assert.Equal(["V", "S", "C"], Marked("vsc", "Visual Studio Code"));
    }

    [Fact]
    public void LooseFuzzy_MarksEachLetter_NeighboursTogether()
    {
        // s-u-c-h-e-n in order across "Mauszeiger und Toucheingabe": that's why it matched (with loose matching only).
        const string name = "Mauszeiger und Toucheingabe";
        var marked = SearchRanking.Highlights("suchen", name, FuzzyMatching.Loose).Select(s => name.Substring(s.Start, s.Length));
        Assert.Equal(["s", "u", "che", "n"], marked);
    }

    [Fact]
    public void StrictFuzzy_MarksTheWordPieces_OrTheTypo()
    {
        Assert.Equal(["V", "S", "Code"], Marked("vscode", "Visual Studio Code"));
        Assert.Equal(["Notep", "d"], Marked("notepd", "Notepad"));
    }

    [Fact]
    public void CaseAndSpacesDontShiftThePositions()
    {
        Assert.Equal(["SUCH"], Marked("  such ", "  SUCHEN"));
        Assert.Equal(["Gerät"], Marked("GERÄT", "Mein Gerät suchen"));
    }

    [Theory]
    [InlineData("", "Notepad")]
    [InlineData("xyz", "Notepad")]
    public void NoMatch_NothingMarked(string query, string name) => Assert.Empty(SearchRanking.Highlights(query, name));

    [Fact]
    public void Highlights_AgreeWithTheScore()
    {
        string[] names = ["Visual Studio Code", "PowerShell", "1Password", "Mauszeiger und Toucheingabe", "Google durchsuchen", "Windows Update"];
        string[] queries = ["v", "vs", "code", "ps", "pass", "suchen", "upd", "wu", "zz", "touch ein"];
        foreach (var name in names)
        {
            foreach (var query in queries)
            {
                Assert.True(
                    (SearchRanking.Score(query, name) > 0) == (SearchRanking.Highlights(query, name).Count > 0),
                    $"\"{query}\" in \"{name}\"");
            }
        }
    }

    // ----- The keyword a result was found by -----

    [Fact]
    public void MatchingKeyword_IsTheFirstThatMatchesByAWordStart()
    {
        string[] keywords = ["Update", "Aktualisierung", "nach Updates suchen"];
        Assert.Equal("nach Updates suchen", TitleKeywordSearch.MatchingKeyword("suchen", keywords));
        Assert.Equal("Aktualisierung", TitleKeywordSearch.MatchingKeyword("aktual", keywords));
        Assert.Null(TitleKeywordSearch.MatchingKeyword("tualis", keywords)); // inside a word: no
        Assert.Null(TitleKeywordSearch.MatchingKeyword("u", keywords));      // one letter: titles only
    }
}
