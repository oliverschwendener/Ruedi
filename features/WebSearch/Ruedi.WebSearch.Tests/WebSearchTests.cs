using Ruedi.Core.Actions;
using Ruedi.Core.Search;
using Ruedi.WebSearch.Core;

namespace Ruedi.WebSearch.Tests;

public class WebSearchTests
{
    private const string SearchWith = "Search with {0}";

    // ----- Engines and URLs -----

    [Fact]
    public void Engines_AreGoogleDuckDuckGoAndBrave() =>
        Assert.Equal(["google", "duckduckgo", "brave"], SearchEngine.All.Select(static e => e.Id));

    [Theory]
    [InlineData("google", "https://www.google.com/search?q=c%23%20records")]
    [InlineData("duckduckgo", "https://duckduckgo.com/?q=c%23%20records")]
    [InlineData("brave", "https://search.brave.com/search?q=c%23%20records")]
    public void ResultsPage_GetsTheQueryEscaped(string id, string url) =>
        Assert.Equal(url, SearchEngine.ById(id)!.UrlFor("  c# records "));

    [Theory]
    [InlineData("google", "https://suggestqueries.google.com/complete/search?client=firefox&hl=de&q=z%C3%BCrich%20w")]
    [InlineData("duckduckgo", "https://duckduckgo.com/ac/?type=list&q=z%C3%BCrich%20w")]
    [InlineData("brave", "https://search.brave.com/api/suggest?q=z%C3%BCrich%20w")]
    public void Suggestions_AreAskedFor_InTheUsersLanguageWhereTheEngineTakesOne(string id, string url) =>
        Assert.Equal(url, SearchEngine.ById(id)!.SuggestUrlFor(" zürich w ", "de"));

    [Theory]
    [InlineData("a&b=c", "a%26b%3Dc")]   // can't add parameters of its own
    [InlineData("50% off", "50%25%20off")]
    [InlineData("#tag ?x", "%23tag%20%3Fx")]
    public void Query_IsEscaped_SoItStaysOneParameter(string query, string escaped) =>
        Assert.Equal("https://www.google.com/search?q=" + escaped, SearchEngine.Google.UrlFor(query));

    [Fact]
    public void UnknownEngine_IsNone() => Assert.Null(SearchEngine.ById("bing"));

    // ----- Suggestions -----

    [Fact]
    public void Suggestions_AreReadFromTheOpenSearchFormat()
    {
        // As Google answers (with extra arrays and objects after the suggestions).
        const string json = """["zürich w",["zürich wetter","zürich weihnachtsmarkt 2026","Zürich Wetter"],[],{"google:suggestsubtypes":[[512]]}]""";
        Assert.Equal(["zürich wetter", "zürich weihnachtsmarkt 2026"], Suggestions.Parse(json, "zürich w"));
    }

    [Fact]
    public void Suggestions_LeaveOutTheTypedQuery_AndEmptyOnes()
    {
        const string json = """["ruedi",["ruedi"," Ruedi ","","ruedi walter",42,null]]""";
        Assert.Equal(["ruedi walter"], Suggestions.Parse(json, " ruedi "));
    }

    [Fact]
    public void Suggestions_AreCappedAtEight()
    {
        var json = "[\"q\",[" + string.Join(",", Enumerable.Range(1, 12).Select(static i => $"\"q {i}\"")) + "]]";
        Assert.Equal(Suggestions.Max, Suggestions.Parse(json, "q").Count);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>rate limited</html>")]
    [InlineData("{\"error\":1}")]
    [InlineData("[\"q\"]")]
    [InlineData("[\"q\", \"not a list\"]")]
    public void AnythingElse_GivesNoSuggestions(string json) => Assert.Empty(Suggestions.Parse(json, "q"));

    // ----- Scopes -----

    [Fact]
    public void EveryEngine_IsAScope_NamedAndFoundByIt()
    {
        var scope = WebSearchResults.ScopeFor(SearchEngine.DuckDuckGo, "Search {0}", ["web", "internet"]);
        Assert.Equal("duckduckgo", scope.Id);
        Assert.Equal("DuckDuckGo", scope.Name);
        Assert.Equal("Search DuckDuckGo", scope.Title);
        Assert.Equal("Search DuckDuckGo", scope.Placeholder);
        Assert.Equal(["duckduckgo", "ddg", "web", "internet"], scope.Keywords);
        Assert.Equal("duckduckgo", scope.IconKey);
        Assert.Null(scope.QueryTitle); // not suggested in the main search
    }

    [Fact]
    public void SuggestedEngine_GetsAQueryTitle_WithItsNameIn_AndRoomForWhatWasTyped()
    {
        var scope = WebSearchResults.ScopeFor(SearchEngine.Brave, "Search {0}", [], "Search {0} for “{1}”");
        Assert.Equal("Search Brave Search for “{0}”", scope.QueryTitle);
    }

    [Fact]
    public void OnlyGoogle_IsSuggestedByDefault() => Assert.Equal(["google"], WebSearchResults.SuggestedByDefault);

    // ----- Results inside an engine -----

    [Fact]
    public void TheTypedQueryComesFirst_ThenTheSuggestions_AllForThatEngine()
    {
        var results = WebSearchResults.Search(SearchEngine.Brave, " zürich w ", ["zürich wetter", "zürich west"], SearchWith);

        Assert.Equal(["zürich w", "zürich wetter", "zürich west"], results.Select(static r => r.Title));
        Assert.Equal([WebSearchResults.TypedQueryId, "zürich wetter", "zürich west"], results.Select(static r => r.LocalId));
        Assert.All(results, static r =>
        {
            Assert.Equal("Search with Brave Search", r.Subtitle);
            Assert.Equal(SearchRanking.AnswerScore, r.Score); // keep this order
            Assert.False(r.CanBeFavorite);
            Assert.Equal("brave", r.IconKey);
        });
        Assert.Equal("https://search.brave.com/search?q=z%C3%BCrich%20w", WebSearchResults.QueryOf(results[0])!.Url);
        Assert.Equal("https://search.brave.com/search?q=z%C3%BCrich%20wetter", WebSearchResults.QueryOf(results[1])!.Url);
    }

    [Fact]
    public void WithoutSuggestions_TheTypedQueryStillShows() =>
        Assert.Equal(["budget"], WebSearchResults.Search(SearchEngine.Google, "budget", [], SearchWith).Select(static r => r.Title));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void NothingTyped_NoResults(string query) =>
        Assert.Empty(WebSearchResults.Search(SearchEngine.Google, query, ["x"], SearchWith));

    // ----- Actions -----

    [Fact]
    public void Enter_OpensTheBrowser_CtrlShiftC_CopiesTheLink()
    {
        Assert.Equal(WebSearchActions.Open, WebSearchActions.All[0]);
        Assert.Equal(ActionEffect.Opens, WebSearchActions.Open.Effect);
        Assert.Equal(ActionEffect.Copies, WebSearchActions.CopyUrl.Effect);
    }

    [Theory]
    [InlineData("https://www.google.com/search?q=x", true)]
    [InlineData("http://example.com/", false)]
    [InlineData("file:///C:/Windows/System32/calc.exe", false)]
    [InlineData("not a url", false)]
    public void OnlyHttpsPages_AreOpened(string url, bool openable) => Assert.Equal(openable, WebSearchActions.IsOpenable(url));

    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(WebSearchActions.All, static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));

    // ----- Icons -----

    [Fact]
    public void EveryEngine_HasItsIcon_AsAPng()
    {
        byte[] pngSignature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];
        Assert.All(SearchEngine.All, engine =>
        {
            var file = Path.Combine(AppContext.BaseDirectory, "Assets", WebSearchResults.IconKeyFor(engine) + ".png");
            Assert.True(File.Exists(file), $"{engine.Name} has no icon");
            Assert.Equal(pngSignature, File.ReadAllBytes(file)[..pngSignature.Length]);
        });
    }
    // ----- Texts -----

    [Fact]
    public void Texts_ExistInEveryLanguage()
    {
        var strings = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Strings.txt"))
            .Where(static line => line.Length > 0 && !line.StartsWith('#'))
            .Select(static line => line.Split('|'))
            .ToDictionary(static parts => parts[0], static parts => parts[1..]);

        string[] keys = ["Source", "Description", "Scope_Title", "Scope_Keywords", "SearchWith", "Setting_Engines", "Setting_EnginesDescription"];
        Assert.All(
            keys.Concat(WebSearchActions.All.Select(static a => a.TitleKey)),
            key =>
            {
                Assert.True(strings.TryGetValue(key, out var texts), $"missing string {key}");
                Assert.All(texts!, text => Assert.False(string.IsNullOrWhiteSpace(text), $"empty translation of {key}"));
            });
        Assert.All(strings["SearchWith"].Concat(strings["Scope_Title"]), static t => Assert.Contains("{0}", t, StringComparison.Ordinal));
    }
}
