using System.Globalization;
using System.Text.Json;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.WebSearch.Core;

/// <summary>A web search engine: where a query goes, and where its suggestions come from.</summary>
/// <param name="Id">Stable: the engine's scope ID, stored in favorites, hidden entries and the settings.</param>
/// <param name="Name">"Google": a name, the same in every language.</param>
/// <param name="ResultsUrl">The results page, with <c>{0}</c> where the escaped query goes.</param>
/// <param name="SuggestUrl">
/// The suggestion service (OpenSearch suggestions JSON), with <c>{0}</c> for the escaped query and <c>{1}</c> for the
/// user's language ("de"), where the engine takes one.
/// </param>
/// <param name="Keywords">Other words its entry in the main search is found by, besides its name.</param>
public sealed record SearchEngine(string Id, string Name, string ResultsUrl, string SuggestUrl, IReadOnlyList<string> Keywords)
{
    public static readonly SearchEngine Google = new(
        "google", "Google",
        "https://www.google.com/search?q={0}",
        "https://suggestqueries.google.com/complete/search?client=firefox&hl={1}&q={0}",
        ["google"]);

    public static readonly SearchEngine DuckDuckGo = new(
        "duckduckgo", "DuckDuckGo",
        "https://duckduckgo.com/?q={0}",
        "https://duckduckgo.com/ac/?type=list&q={0}",
        ["duckduckgo", "ddg"]);

    public static readonly SearchEngine Brave = new(
        "brave", "Brave Search",
        "https://search.brave.com/search?q={0}",
        "https://search.brave.com/api/suggest?q={0}",
        ["brave"]);

    /// <summary>Every engine, in the order the main search and the settings list them.</summary>
    public static readonly IReadOnlyList<SearchEngine> All = [Google, DuckDuckGo, Brave];

    /// <summary>The engine with <paramref name="id"/>, or null.</summary>
    public static SearchEngine? ById(string? id) => All.FirstOrDefault(e => e.Id == id);

    /// <summary>The results page for <paramref name="query"/>: "c# records" → "…?q=c%23%20records".</summary>
    public string UrlFor(string query) =>
        string.Format(CultureInfo.InvariantCulture, ResultsUrl, Uri.EscapeDataString(query.Trim()));

    /// <summary>The suggestions for <paramref name="query"/>, in <paramref name="language"/> where the engine takes one.</summary>
    public string SuggestUrlFor(string query, string language) =>
        string.Format(CultureInfo.InvariantCulture, SuggestUrl, Uri.EscapeDataString(query.Trim()), Uri.EscapeDataString(language));
}

/// <summary>A search for one engine, as one result shows it: what was typed, or one of the engine's suggestions.</summary>
public sealed record WebQuery(SearchEngine Engine, string Query)
{
    public string Url => Engine.UrlFor(Query);
}

/// <summary>Reads an engine's suggestions: the OpenSearch suggestions format all three use, <c>["query", ["s1", "s2", …]]</c>.</summary>
public static class Suggestions
{
    /// <summary>How many suggestions show at most, below the typed query.</summary>
    public const int Max = 8;

    /// <summary>
    /// The suggestions in <paramref name="json"/>, without the typed query itself (it's the first result anyway) and
    /// without repeats; none if the answer isn't in that format.
    /// </summary>
    public static IReadOnlyList<string> Parse(string json, string query)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement is not { ValueKind: JsonValueKind.Array } root
                || root.GetArrayLength() < 2
                || root[1] is not { ValueKind: JsonValueKind.Array } list)
            {
                return [];
            }

            var typed = query.Trim();
            return list.EnumerateArray()
                .Where(static s => s.ValueKind == JsonValueKind.String)
                .Select(static s => s.GetString()!.Trim())
                .Where(s => s.Length > 0 && !string.Equals(s, typed, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(Max)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}

/// <summary>The engines as scopes of the main search, and what a search inside one shows.</summary>
public static class WebSearchResults
{
    public const string ProviderId = "websearch";

    /// <summary>An engine's entry and its results show the engine's icon: "google" → its key.</summary>
    public static string IconKeyFor(SearchEngine engine) => engine.Id;

    /// <summary>The checklist setting of engines the user turned off (unchecked); all are on by default.</summary>
    public const string DisabledEnginesKey = "disabledEngines";

    /// <summary>The local ID of the result that searches for exactly what was typed.</summary>
    public const string TypedQueryId = "<query>";

    /// <summary>
    /// The setting (a sub switch of the engines' checklist) of engines whose search every main search suggests for
    /// what was typed (<see cref="SearchScope.QueryTitle"/>). Off unless turned on, except for <see cref="SuggestedByDefault"/>.
    /// </summary>
    public const string SuggestedEnginesKey = "suggestedEngines";

    /// <summary>The engines suggested until the user switches any: Google only, so the main search ends with one web item.</summary>
    public static readonly IReadOnlyList<string> SuggestedByDefault = [SearchEngine.Google.Id];

    /// <param name="title">"Search {0}", localized: the entry's title and the placeholder.</param>
    /// <param name="keywords">Words every engine's entry is found by ("web", "internet"), localized.</param>
    /// <param name="queryTitle">
    /// "Search {0} for “{1}”", localized ({0} the engine, {1} what was typed), when every main search suggests this
    /// engine; null when it doesn't.
    /// </param>
    public static SearchScope ScopeFor(SearchEngine engine, string title, IReadOnlyList<string> keywords, string? queryTitle = null)
    {
        var text = string.Format(CultureInfo.CurrentCulture, title, engine.Name);
        // The scope's query title takes what was typed as {0}: the engine goes in now, {0} stays for the query.
        var query = queryTitle is null ? null : string.Format(CultureInfo.CurrentCulture, queryTitle, engine.Name, "{0}");
        return new SearchScope(engine.Id, engine.Name, text, text, [.. engine.Keywords, .. keywords], IconKeyFor(engine), QueryTitle: query);
    }

    /// <summary>
    /// Inside an engine's scope: first the search for exactly what was typed (Enter searches it), then the engine's
    /// suggestions; nothing while nothing is typed. They keep this order (all rank as answers) and are never
    /// favorites, since they only exist for this query.
    /// </summary>
    /// <param name="searchWith">"Search with {0}", localized: the subtitle of every result.</param>
    public static List<SearchResult> Search(SearchEngine engine, string query, IReadOnlyList<string> suggestions, string searchWith)
    {
        var typed = query.Trim();
        if (typed.Length == 0)
        {
            return [];
        }

        var subtitle = string.Format(CultureInfo.CurrentCulture, searchWith, engine.Name);
        return suggestions
            .Select(s => (Id: s, Text: s))
            .Prepend((Id: TypedQueryId, Text: typed))
            .Select(s => new SearchResult(ProviderId, s.Id, s.Text)
            {
                Subtitle = subtitle,
                IconKey = IconKeyFor(engine),
                Data = new WebQuery(engine, s.Text),
                Score = SearchRanking.AnswerScore,
                CanBeFavorite = false,
            })
            .ToList();
    }

    public static WebQuery? QueryOf(SearchResult result) => result.Data as WebQuery;
}

/// <summary>The actions a web search gets; the first one runs on Enter.</summary>
public static class WebSearchActions
{
    private const uint Enter = 0x0D;

    public static readonly ResultAction Open = new(
        "open", "Action_Open", "", ActionEffect.Opens, new HotkeyGesture(HotkeyModifiers.None, Enter)); // Globe

    public static readonly ResultAction CopyUrl = new(
        "copyUrl", "Action_CopyUrl", "", ActionEffect.Copies, // Link
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

    public static readonly IReadOnlyList<ResultAction> All = [Open, CopyUrl];

    /// <summary>Only web pages are opened: the shell would run anything else.</summary>
    public static bool IsOpenable(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps;
}
