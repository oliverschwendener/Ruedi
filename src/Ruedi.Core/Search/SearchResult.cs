namespace Ruedi.Core.Search;

/// <summary>One entry of the result list, from any source (apps today; bookmarks, files, … later).</summary>
/// <param name="ProviderId">The <see cref="ISearchProvider.Id"/> of the provider that produced it, e.g. "apps".</param>
/// <param name="LocalId">Unique within the provider: an app's AUMID, a URL, a path, …</param>
/// <param name="Title">Shown in the list and used for ranking.</param>
public sealed record SearchResult(string ProviderId, string LocalId, string Title)
{
    /// <summary>
    /// Unique across providers, e.g. "apps:Microsoft.WindowsCalculator_8wekyb3d8bbwe!App". Favorites are stored by
    /// it, so results of different sources can never collide.
    /// </summary>
    public string Id => MakeId(ProviderId, LocalId);

    /// <summary>Secondary text (e.g. a URL or a folder); null for none.</summary>
    public string? Subtitle { get; init; }

    /// <summary>
    /// Passed to <see cref="ISearchProvider.LoadIconAsync"/>; results of one provider with the same key share one
    /// icon (e.g. all bookmarks of a site). Null: the result has no icon.
    /// </summary>
    public string? IconKey { get; init; }

    /// <summary>Whatever the provider's actions need (an app's target path, …). Opaque to the launcher.</summary>
    public object? Data { get; init; }

    /// <summary>
    /// How well the result matches the query, when its title isnt what was matched (a calculations answer to
    /// "12*7"): see <see cref="SearchRanking"/>. Null, the default: ranked by how well the title matches.
    /// </summary>
    public int? Score { get; init; }

    /// <summary>
    /// Other words it's found by (<see cref="TitleKeywordSearch"/>): Windows Settings pages, commands, scope entries.
    /// When it's found only by one of them, the list shows that keyword next to it, so it's clear why it's there.
    /// </summary>
    public IReadOnlyList<string> Keywords { get; init; } = [];

    /// <summary>
    /// A message from the source rather than an answer ("Enter your API key", "Can't reach the service"). The list
    /// shows it like any result; the text editor layout (<see cref="ScopeLayout.TextEditor"/>) as a notice bar above
    /// the output, its main action as a button.
    /// </summary>
    public bool IsNotice { get; init; }

    /// <summary>
    /// A shortcut offered on every search rather than a match (a scope's query entry, see
    /// <see cref="SearchScope.QueryTitle"/>): it shows after everything that matched, also after matches with no
    /// score of their own (found only by a keyword), and doesn't count when its section is ranked.
    /// </summary>
    public bool IsFallback { get; init; }

    /// <summary>Whether the user can make it a favorite; not for results that only exist for one query.</summary>
    public bool CanBeFavorite { get; init; } = true;

    public static string MakeId(string providerId, string localId) => $"{providerId}:{localId}";
}
