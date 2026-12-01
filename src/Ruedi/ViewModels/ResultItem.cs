using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Ruedi.Core.Search;

namespace Ruedi.ViewModels;

/// <summary>One row of the results list: a <see cref="SearchResult"/> from any provider, plus its UI state.</summary>
public sealed partial class ResultItem : ObservableObject
{
    public ResultItem(SearchResult result, ResultLayout layout)
    {
        Result = result;
        Layout = layout;
        TitleHighlights = [];
        MatchedKeyword = string.Empty;
        KeywordHighlights = [];
    }

    public SearchResult Result { get; }

    /// <summary>Row and icon size, shared by all items.</summary>
    public ResultLayout Layout { get; }

    /// <summary>Unique across providers; favorites are stored by it.</summary>
    public string Id => Result.Id;

    public string Title => Result.Title;

    /// <summary>Secondary text after the title (a bookmark's site); empty for none.</summary>
    public string Subtitle => Result.Subtitle ?? string.Empty;

    /// <summary>Space between title and subtitle, only when there is a subtitle.</summary>
    public string SubtitleSeparator => Result.Subtitle is null ? string.Empty : "   ";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PlaceholderVisibility))]
    public partial ImageSource? Icon { get; set; }

    public bool IconRequested { get; set; }

    /// <summary>Shown via the Favorites section (no per-row marker); screen readers hear it through <see cref="ToString"/>.</summary>
    [ObservableProperty]
    public partial bool IsFavorite { get; set; }

    public Visibility PlaceholderVisibility => Icon is null ? Visibility.Visible : Visibility.Collapsed;

    // ----- Why it matched -----

    /// <summary>The characters of the title that matched the query, highlighted in the row.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TextSpan> TitleHighlights { get; private set; }

    /// <summary>The keyword it was found by, when the title didn't match; shown as a chip after the title.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeywordVisibility))]
    public partial string MatchedKeyword { get; private set; }

    /// <summary>The characters of <see cref="MatchedKeyword"/> that matched the query.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<TextSpan> KeywordHighlights { get; private set; }

    public Visibility KeywordVisibility => MatchedKeyword.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// Works out why the result matches <paramref name="query"/>: the matching part of its title, or else the keyword
    /// it was found by. Nothing for an empty query, or for a result ranked by its own score (a calculation's answer:
    /// its title isn't what was matched).
    /// </summary>
    /// <param name="highlight">
    /// Whether to mark the matching letters (the "Highlight matches" setting). The keyword shows either way: without
    /// it, a result found by a keyword would have no visible reason to be there.
    /// </param>
    public void ShowMatch(string query, bool highlight)
    {
        var byTitle = string.IsNullOrWhiteSpace(query) || Result.Score is not null ? [] : SearchRanking.Highlights(query, Title);
        var keyword = byTitle.Count > 0 || string.IsNullOrWhiteSpace(query) || Result.Score is not null
            ? null
            : TitleKeywordSearch.MatchingKeyword(query, Result.Keywords);
        TitleHighlights = highlight ? byTitle : [];
        MatchedKeyword = keyword ?? string.Empty;
        KeywordHighlights = highlight && keyword is not null ? SearchRanking.Highlights(query, keyword) : [];
    }

    /// <summary>Used by UI Automation (screen readers) as the list item's name.</summary>
    public override string ToString() => IsFavorite ? Ruedi.Services.Loc.Format("Item_FavoriteName", Title) : Title;
}
