namespace Ruedi.ViewModels;

/// <summary>
/// One section of the result list ("Favorites", "All" / "Search results"). Deriving from List is the grouping shape
/// CollectionViewSource expects with IsSourceGrouped: the section is its items, plus a header.
/// </summary>
public sealed class ResultSection : List<ResultItem>
{
    public ResultSection(string title, IEnumerable<ResultItem> items)
        : base(items)
    {
        Title = title;
    }

    public string Title { get; }
}
