namespace Ruedi.Core.Search;

/// <summary>
/// How the main search arranges the results below the favorites (<see cref="SearchAggregator.Grouping"/>): the
/// "Group search results" setting. Favorites always have their own section at the top.
/// </summary>
public enum ResultGrouping
{
    /// <summary>A section per search source, titled with its name; the one with the best match first. The default.</summary>
    BySource,

    /// <summary>One list of every source's results, best match first.</summary>
    Flat,
}
