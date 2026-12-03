namespace Ruedi.Core.Search;

/// <summary>
/// A search of its own, for a source that would crowd the main search (files, the web, …): the source isn't asked
/// there. Instead, the main search lists one entry per scope ("Search files and folders", "Search Google"); choosing
/// one switches the launcher to that scope, where only its source answers, asked with the scope
/// (<see cref="ISearchProvider.QueryAsync(SearchScope, string, CancellationToken)"/>). Esc (or Backspace in an empty
/// search box, or the back button) goes back. Declared by <see cref="ISearchProvider.Scopes"/>; the launcher does the rest.
/// </summary>
/// <param name="Id">Unique among the source's scopes and stable: favorites and hidden entries are stored by it.</param>
/// <param name="Name">Shown next to the search box inside the scope, e.g. "Google" or "Files and folders". Localized.</param>
/// <param name="Title">The entry's title in the main search, e.g. "Search Google". Localized.</param>
/// <param name="Placeholder">The search box's placeholder inside the scope. Localized.</param>
/// <param name="Keywords">Other words the entry is found by in the main search ("web", "internet"). Localized.</param>
/// <param name="IconKey">The entry's icon (see <see cref="ISearchProvider.LoadIconAsync"/>), or null for none.</param>
/// <param name="Choices">
/// Options the user picks inside the scope, e.g. a translation's source and target language: drop-downs next to the
/// scope's name, in this order. Ctrl+L opens the main one (<see cref="ScopeChoice.IsMain"/>, else the first),
/// Ctrl+Shift+L the first other one. The source reads the picked values from the scope it's asked with
/// (<see cref="ValueOf"/>). Null or empty for none.
/// </param>
/// <param name="Layout">How the launcher shows the scope: a result list (the default) or a text editor.</param>
/// <param name="QueryTitle">
/// A shortcut into the scope from any main search, e.g. "Search files and folders for “{0}”" ({0} is what was typed):
/// whenever something is typed in the main search, it lists this entry too, below what matched, and choosing it opens
/// the scope with what was typed already searched for. Localized. Null, the default: no such entry.
/// </param>
public sealed record SearchScope(
    string Id, string Name, string Title, string Placeholder, IReadOnlyList<string> Keywords, string? IconKey = null,
    IReadOnlyList<ScopeChoice>? Choices = null, ScopeLayout Layout = ScopeLayout.List, string? QueryTitle = null)
{
    /// <summary>The scope's options, none when it has none.</summary>
    public IReadOnlyList<ScopeChoice> AllChoices => Choices ?? [];

    /// <summary>The option Ctrl+L opens: the one marked main, else the first; null without options.</summary>
    public ScopeChoice? MainChoice => AllChoices.FirstOrDefault(static c => c.IsMain) ?? (AllChoices.Count > 0 ? AllChoices[0] : null);

    /// <summary>The option Ctrl+Shift+L opens: the first that isn't the main one; null if there's no other.</summary>
    public ScopeChoice? OtherChoice => AllChoices.FirstOrDefault(c => !ReferenceEquals(c, MainChoice));

    /// <summary>The picked value of the option <paramref name="choiceId"/>, or null if the scope has no such option.</summary>
    public string? ValueOf(string choiceId) => AllChoices.FirstOrDefault(c => c.Id == choiceId)?.Value;

    /// <summary>The same scope with <paramref name="value"/> picked in option <paramref name="choiceId"/>.</summary>
    public SearchScope Pick(string choiceId, string value) =>
        this with { Choices = [.. AllChoices.Select(c => c.Id == choiceId ? c.Pick(value) : c)] };
}

/// <summary>
/// The layouts the launcher offers a scope. A source picks one; it never draws its own UI. Each layout feeds the source
/// the same way (<see cref="ISearchProvider.QueryAsync(SearchScope, string, CancellationToken)"/>) and shows its
/// results differently. A new layout is added here when a source needs one, and then serves every source.
/// </summary>
public enum ScopeLayout
{
    /// <summary>The search line in the header, the results as a list: what the main search and most scopes use.</summary>
    List,

    /// <summary>
    /// Text in, text out: a multi-line input box (Enter makes a new line), and below it the first result's title in a
    /// read-only output box, labelled with its subtitle. A notice (<see cref="SearchResult.IsNotice"/>) shows as a bar
    /// with its action as a button. Ctrl+Enter runs the result's main action. For translating, formatting, converting.
    /// </summary>
    TextEditor,
}

/// <summary>An option of a scope (<see cref="SearchScope.Choices"/>), shown as a drop-down in the search header.</summary>
/// <param name="Id">Unique among the scope's options: the source reads the value by it ("target").</param>
/// <param name="Title">What it is, for screen readers, tooltips and the footer: "Target language". Localized.</param>
/// <param name="Options">What can be picked, in display order.</param>
/// <param name="Value">The picked option's value; the source's default when the scope opens.</param>
/// <param name="IsMain">The option changed most: Ctrl+L opens it, and the footer shows its hint.</param>
public sealed record ScopeChoice(string Id, string Title, IReadOnlyList<Settings.SettingOption> Options, string Value, bool IsMain = false)
{
    /// <summary>The same choice with <paramref name="value"/> picked; unchanged if it isn't an option.</summary>
    public ScopeChoice Pick(string value) => Options.Any(o => o.Value == value) ? this with { Value = value } : this;

    public int SelectedIndex => Math.Max(0, Options.ToList().FindIndex(o => o.Value == Value));
}

/// <summary>
/// What a query entry (<see cref="SearchScope.QueryTitle"/>) carries: the scope it opens, and what to search for there.
/// </summary>
public sealed record ScopeQuery(SearchScope Scope, string Query);

/// <summary>The entries scopes get in the main search (<see cref="SearchScope"/>).</summary>
public static class ScopeEntries
{
    /// <summary>An entry's local ID: never one of the source's own (no path, URL or name looks like it).</summary>
    public static string LocalId(SearchScope scope) => $"<scope:{scope.Id}>";

    /// <summary>A query entry's local ID: one per scope, whatever was typed.</summary>
    public static string QueryLocalId(SearchScope scope) => $"<scope:{scope.Id}:query>";

    /// <summary>
    /// The query entry (<see cref="SearchScope.QueryTitle"/>) for <paramref name="query"/>, or null when the scope has
    /// none or nothing was typed. It exists for this query only (no favorite), and shows after every match
    /// (<see cref="SearchResult.IsFallback"/>), so Enter still opens the best match when something matched.
    /// </summary>
    public static SearchResult? QueryEntryFor(ISearchProvider provider, SearchScope scope, string query)
    {
        var typed = query.Trim();
        if (scope.QueryTitle is not { } title || typed.Length == 0)
        {
            return null;
        }

        return new(provider.Id, QueryLocalId(scope), string.Format(System.Globalization.CultureInfo.CurrentCulture, title, typed))
        {
            IconKey = scope.IconKey,
            Data = new ScopeQuery(scope, typed),
            Score = 0, // its title contains the query, but it isn't a match
            IsFallback = true,
            CanBeFavorite = false,
        };
    }

    /// <summary>
    /// The entry for one of <paramref name="provider"/>'s scopes. It belongs to the provider (its section, its icons),
    /// so it can be a favorite or hidden like any other result.
    /// </summary>
    public static SearchResult EntryFor(ISearchProvider provider, SearchScope scope) =>
        new(provider.Id, LocalId(scope), scope.Title)
        {
            IconKey = scope.IconKey,
            Data = scope,
            Keywords = scope.Keywords,
        };

    /// <summary>
    /// The entries that match <paramref name="query"/> (by title or keyword, like commands; all for an empty one),
    /// then the scopes' query entries.
    /// </summary>
    public static IReadOnlyList<SearchResult> Search(ISearchProvider provider, IEnumerable<SearchScope> scopes, string query)
    {
        var all = scopes.ToList();
        var matches = TitleKeywordSearch.Search(
            all.Select(scope => EntryFor(provider, scope)), query, static r => r.Title, static r => ((SearchScope)r.Data!).Keywords);
        var queryEntries = all.Select(scope => QueryEntryFor(provider, scope, query)).OfType<SearchResult>().ToList();
        return queryEntries.Count == 0 ? matches : [.. matches, .. queryEntries];
    }

    /// <summary>Whether <paramref name="result"/> opens a scope: a scope's entry or its query entry.</summary>
    public static bool IsEntry(SearchResult result) => ScopeOf(result) is not null;

    /// <summary>The scope <paramref name="result"/> opens, or null if it isn't a scope's entry.</summary>
    public static SearchScope? ScopeOf(SearchResult result) => result.Data switch
    {
        SearchScope scope when result.LocalId == LocalId(scope) => scope,
        ScopeQuery entry when result.LocalId == QueryLocalId(entry.Scope) => entry.Scope,
        _ => null,
    };

    /// <summary>What to search for in the scope <paramref name="result"/> opens: empty, except for a query entry.</summary>
    public static string QueryOf(SearchResult result) => result.Data is ScopeQuery entry ? entry.Query : string.Empty;
}
