namespace Ruedi.Core.Search;

/// <summary>
/// The matching for every list of items with a title and other words for them (keywords): Windows Settings pages,
/// Ruedi's and the system's commands, scopes' entries. One rule everywhere, so what finds what is predictable:
/// <list type="bullet">
/// <item>Titles are matched like every title in Ruedi (<see cref="SearchRanking"/>: exact, start, word start, parts of
/// words, fuzzy), best first. "suchen" finds "Mein Gerät suchen" and, further down, "Google durchsuchen".</item>
/// <item>Keywords only by the start of their words ("power off" finds "Shut down", "off" doesn't), and only from two
/// letters on: there are many short keywords, and anything looser would match almost any input. They come after
/// the title matches.</item>
/// </list>
/// </summary>
public static class TitleKeywordSearch
{
    /// <summary>A query shorter than this is matched against titles only; one letter would match most keywords.</summary>
    public const int MinKeywordQueryLength = 2;

    // Exact, start, word start ("mode" → "dark mode") or every word a word start ("mode dark"). Far above any fuzzy
    // match, so keywords are scored without fuzzy matching (the same answer, without the work).
    private const int KeywordMinScore = SearchRanking.TokensScore;

    /// <summary>
    /// The items matching <paramref name="query"/>: title matches first (best first), then keyword matches. An empty
    /// query returns every item, alphabetical by title, like the other sources' lists without a search term.
    /// </summary>
    public static List<T> Search<T>(
        IEnumerable<T> items, string query, Func<T, string> title, Func<T, IEnumerable<string>> keywords)
    {
        var all = items.ToList();
        var term = query.Trim();
        var results = SearchRanking.Filter(all, term.Length == 0 ? null : term, title);
        if (term.Length >= MinKeywordQueryLength)
        {
            var byTitle = results.ToHashSet();
            results.AddRange(all.Where(item => !byTitle.Contains(item) && MatchingKeyword(term, keywords(item)) is not null));
        }

        return results;
    }

    /// <summary>
    /// The first of <paramref name="keywords"/> that <paramref name="query"/> matches by the start of its words, or
    /// null: what the list shows to explain a result found only by a keyword.
    /// </summary>
    public static string? MatchingKeyword(string query, IEnumerable<string> keywords)
    {
        var term = query.Trim();
        return term.Length < MinKeywordQueryLength
            ? null
            : keywords.FirstOrDefault(k => SearchRanking.Score(term, k, FuzzyMatching.Off) >= KeywordMinScore);
    }

    /// <summary>"exit, close , ,stop" → ["exit", "close", "stop"]: keywords as written in a Strings.txt.</summary>
    public static IReadOnlyList<string> ParseKeywords(string text) =>
        text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
