using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Settings;

namespace Ruedi.Core.Search;

/// <summary>
/// A source of search results with its own actions (apps, bookmarks, files, …). Adding a source means writing one
/// provider and registering it; the launcher (result list, action panel, favorites, keyboard handling) works on
/// <see cref="SearchResult"/> and <see cref="ResultAction"/> only.
/// </summary>
/// <remarks>Members are called on the UI thread; providers move slow work off it themselves.</remarks>
public interface ISearchProvider
{
    /// <summary>Short, stable, lowercase ID; prefixes result IDs (see <see cref="SearchResult.Id"/>), so never change it.</summary>
    string Id { get; }

    /// <summary>Localized name of the source ("Apps", "Bookmarks", …), used as its section title.</summary>
    string DisplayName { get; }

    /// <summary>Localized one-line description of the source, shown on its page in the settings window.</summary>
    string Description { get; }

    /// <summary>Segoe Fluent Icons glyph of the source, shown next to its name in the settings window.</summary>
    string Glyph { get; }

    /// <summary>
    /// The source's own settings, in display order, with localized texts. Its page in the settings window shows
    /// these below the on/off switch every source has (<see cref="FeatureSettings.IsEnabled"/>). None by default.
    /// </summary>
    IReadOnlyList<FeatureSetting> Settings => [];

    /// <summary>
    /// How long to wait after a keystroke before querying (debounce), for sources where a query costs something
    /// (e.g. the Windows Search index). Zero, the default, queries on every keystroke. A newer query cancels the wait.
    /// </summary>
    TimeSpan QueryDelay => TimeSpan.Zero;

    /// <summary>
    /// The searches of its own this source offers (<see cref="SearchScope"/>; one for files, one per engine for the
    /// web). A source with any isn't asked in the main search, which lists an entry per scope instead, only inside a
    /// scope. None, the default: it answers in the main search. Read each time the entries are shown, so they follow
    /// the display language and the source's settings.
    /// </summary>
    IReadOnlyList<SearchScope> Scopes => [];

    /// <summary>The provider's data changed (e.g. an app was installed); the launcher queries again.</summary>
    event EventHandler? ResultsChanged;

    /// <summary>
    /// Results for <paramref name="query"/>, best first. An empty query asks for what to show without a search term
    /// (everything, for small in-memory sources like apps).
    /// </summary>
    Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken);

    /// <summary>
    /// Results for <paramref name="query"/> inside one of this source's <see cref="Scopes"/>. By default the same as
    /// <see cref="QueryAsync(string, CancellationToken)"/>; a source with several scopes tells them apart here.
    /// </summary>
    Task<IReadOnlyList<SearchResult>> QueryAsync(SearchScope scope, string query, CancellationToken cancellationToken) =>
        QueryAsync(query, cancellationToken);

    /// <summary>
    /// The actions that apply to <paramref name="result"/> right now, in display order. The first one is the primary
    /// action (Enter). The launcher adds its own actions (favorites) to these.
    /// </summary>
    IReadOnlyList<ResultAction> GetActions(SearchResult result);

    /// <summary>
    /// The localized title of one of this provider's actions (<see cref="ResultAction.TitleKey"/> resolved in the
    /// provider's own strings).
    /// </summary>
    string GetActionTitle(ResultAction action);

    /// <summary>
    /// What to ask before one of this provider's actions runs, localized: the question
    /// (<see cref="ResultAction.ConfirmationKey"/> resolved in the provider's own strings) and what happens if the user
    /// says yes. Only called for actions that have a question; a provider that declares such an action implements it.
    /// </summary>
    ActionConfirmation GetConfirmation(ResultAction action) => new(GetActionTitle(action));

    /// <summary>Runs one of the actions <see cref="GetActions"/> returned for <paramref name="result"/>.</summary>
    Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action);

    /// <summary>The icon for <see cref="SearchResult.IconKey"/>, <paramref name="size"/> pixels square, or null.</summary>
    Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken);
}
