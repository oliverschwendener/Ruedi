namespace Ruedi.Core.Search;

/// <summary>
/// What the result list shows for one query, as the <see cref="SearchAggregator"/> composed it: favorites first,
/// then one section per source (or one for all of them, <see cref="ResultGrouping.Flat"/>). <see cref="Results"/> is
/// the same items flat, in display order.
/// </summary>
/// <param name="Query">The query these results are for.</param>
/// <param name="Results">Every result in display order (all sections concatenated).</param>
/// <param name="Sections">The non-empty sections in display order.</param>
/// <param name="IsComplete">False while some providers haven't answered this query yet.</param>
public sealed record SearchSnapshot(
    string Query,
    IReadOnlyList<SearchResult> Results,
    IReadOnlyList<SearchSection> Sections,
    bool IsComplete)
{
    public static readonly SearchSnapshot Empty = new(string.Empty, [], [], IsComplete: false);
}

public enum SearchSectionKind
{
    /// <summary>The user's favorites among the results, from any source.</summary>
    Favorites,

    /// <summary>Everything else from one provider (<see cref="SearchSection.ProviderId"/>).</summary>
    Source,

    /// <summary>Everything else from every provider, in one list (<see cref="ResultGrouping.Flat"/>).</summary>
    All,
}

/// <summary>One section of a <see cref="SearchSnapshot"/>.</summary>
/// <param name="ProviderId">The provider of a <see cref="SearchSectionKind.Source"/> section; null for the others.</param>
public sealed record SearchSection(SearchSectionKind Kind, string? ProviderId, IReadOnlyList<SearchResult> Results);
