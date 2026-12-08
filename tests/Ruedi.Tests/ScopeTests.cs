using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Imaging;
using Ruedi.Core.Input;
using Ruedi.Core.Search;

namespace Ruedi.Tests;

/// <summary>
/// Scopes: a source with a search of its own stays out of the main search, which lists an entry for it instead;
/// inside the scope only that source answers. Tested with a made-up source: nothing here is about files.
/// </summary>
public sealed class ScopeTests : IDisposable
{
    private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;

    public ScopeTests() => SynchronizationContext.SetSynchronizationContext(null);

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(_previousContext);

    private sealed class Source(string id, IReadOnlyList<SearchScope> scopes, params string[] titles) : ISearchProvider
    {
        public string Id => id;

        public string DisplayName => id;

        public string Description => id;

        public string Glyph => "\uE721";

        public IReadOnlyList<SearchScope> Scopes => scopes;

        public List<string> Queries { get; } = [];

        /// <summary>Queries inside a scope: which scope it was asked with, and what was typed.</summary>
        public List<(string Scope, string Query)> ScopedQueries { get; } = [];

        public event EventHandler? ResultsChanged;

        public void RaiseResultsChanged() => ResultsChanged?.Invoke(this, EventArgs.Empty);

        public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            return Task.FromResult<IReadOnlyList<SearchResult>>(Matching(query, prefix: ""));
        }

        public Task<IReadOnlyList<SearchResult>> QueryAsync(SearchScope scope, string query, CancellationToken cancellationToken)
        {
            ScopedQueries.Add((scope.Id, query));
            return Task.FromResult<IReadOnlyList<SearchResult>>(Matching(query, prefix: scope.Name + ": "));
        }

        private List<SearchResult> Matching(string query, string prefix) =>
            titles
                .Where(t => string.IsNullOrWhiteSpace(query) || SearchRanking.Score(query, t) > 0)
                .Select(t => new SearchResult(id, t.ToLowerInvariant(), prefix + t))
                .ToList();

        public IReadOnlyList<ResultAction> GetActions(SearchResult result) => [];

        public string GetActionTitle(ResultAction action) => action.TitleKey;

        public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action) => throw new NotSupportedException();

        public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    // A made-up source with two searches of its own, like one per web search engine.
    private static readonly SearchScope Maps = new("maps", "Maps", "Search maps", "Search maps", ["places", "map"], "maps");
    private static readonly SearchScope News = new("news", "News", "Search news", "Search news", ["headlines"], "news");

    private readonly Source _apps = new("apps", [], "Notepad", "Paint", "Web Browser");
    private readonly Source _web = new("web", [Maps, News], "Weather in Bern", "Paint tutorial");

    private SearchAggregator Create(Func<string, bool>? isEnabled = null) =>
        new([_apps, _web], static _ => false, isEnabled: isEnabled);

    private static List<string> Titles(SearchAggregator aggregator) => aggregator.Current.Results.Select(static r => r.Title).ToList();

    // ----- Main search -----

    [Fact]
    public void MainSearch_DoesNotAskTheScopedSource_AndListsAnEntryPerScope()
    {
        using var aggregator = Create();

        aggregator.Search("");

        Assert.Empty(_web.Queries);
        Assert.Empty(_web.ScopedQueries);
        Assert.Equal(["Notepad", "Paint", "Web Browser", "Search maps", "Search news"], Titles(aggregator));
        var entry = aggregator.Current.Results[^2];
        Assert.True(ScopeEntries.IsEntry(entry));
        Assert.Equal("web", entry.ProviderId);
        Assert.Equal("<scope:maps>", entry.LocalId);
        Assert.Equal("maps", entry.IconKey);
        Assert.Same(Maps, entry.Data);
    }

    [Theory]
    [InlineData("maps", "Search maps")]      // by title
    [InlineData("places", "Search maps")]    // by keyword
    [InlineData("headlines", "Search news")]
    public void Entry_IsFoundByTitleOrKeyword(string query, string title)
    {
        using var aggregator = Create();
        aggregator.Search(query);
        Assert.Equal([title], Titles(aggregator));
        Assert.Empty(_web.Queries);
    }

    [Fact]
    public void Entries_StayOut_OfUnrelatedSearches()
    {
        using var aggregator = Create();
        aggregator.Search("paint");
        Assert.Equal(["Paint"], Titles(aggregator)); // not "Paint tutorial" from the scoped source, nor its entries
    }

    [Fact]
    public void Entries_OfASourceThatIsOff_AreNotListed()
    {
        using var aggregator = Create(isEnabled: static id => id != "web");
        aggregator.Search("");
        Assert.Equal(["Notepad", "Paint", "Web Browser"], Titles(aggregator));
    }

    // ----- Inside a scope -----

    [Fact]
    public void InsideAScope_OnlyItsSourceAnswers_AskedWithThatScope()
    {
        using var aggregator = Create();
        aggregator.Search("paint");
        _apps.Queries.Clear();

        aggregator.SetScope("web", News);
        aggregator.Search("paint");

        Assert.Equal("web", aggregator.ScopeId);
        Assert.Same(News, aggregator.Scope);
        Assert.Equal(["News: Paint tutorial"], Titles(aggregator));
        Assert.Empty(_apps.Queries);
        Assert.Empty(_web.Queries); // never the unscoped query
        Assert.Equal([("news", "paint")], _web.ScopedQueries);
    }

    [Fact]
    public void InsideAScope_ItsSourceKeepsItsSection_AlsoWithOneList()
    {
        using var aggregator = Create();
        aggregator.Grouping = ResultGrouping.Flat;

        aggregator.SetScope("web", News);
        aggregator.Search("paint");

        var section = Assert.Single(aggregator.Current.Sections);
        Assert.Equal((SearchSectionKind.Source, "web"), (section.Kind, section.ProviderId));
    }

    [Fact]
    public void LeavingTheScope_ShowsTheMainSearchAgain_WithoutTheScopedResults()
    {
        using var aggregator = Create();
        aggregator.SetScope("web", Maps);
        aggregator.Search("paint");

        aggregator.SetScope(null, null);
        aggregator.Search("paint");

        Assert.Null(aggregator.ScopeId);
        Assert.Null(aggregator.Scope);
        Assert.Equal(["Paint"], Titles(aggregator));
    }

    [Fact]
    public void Changes_ShowWhereTheSourceIsAsked_OrItsEntriesAre()
    {
        using var aggregator = Create();
        aggregator.Search("");
        var published = 0;
        aggregator.Updated += (_, _) => published++;

        // In the main search, a scoped source's change may change its entries (which engines it offers).
        _web.RaiseResultsChanged();
        Assert.Equal(1, published);
        Assert.Empty(_web.Queries);

        aggregator.SetScope("web", Maps);
        aggregator.Search("");
        published = 0;
        _apps.RaiseResultsChanged(); // in the web scope: apps aren't asked
        Assert.Equal(0, published);
        _web.RaiseResultsChanged();  // its own source: asked again (new suggestions, say)
        Assert.Equal(1, published);
    }
    // ----- Keys and actions -----

    private static readonly HotkeyGesture Esc = new(HotkeyModifiers.None, 0x1B);
    private static readonly HotkeyGesture Backspace = new(HotkeyModifiers.None, 0x08);

    [Fact]
    public void Esc_GoesBack_InAScope_AndCloses_InTheMainSearch()
    {
        Assert.Equal(LauncherCommandKind.LeaveScope, LauncherKeyMap.ForSearchBox(Esc, static () => null, new SearchBoxState(InScope: true)).Kind);
        Assert.Equal(LauncherCommandKind.HideLauncher, LauncherKeyMap.ForSearchBox(Esc, static () => null).Kind);
    }

    [Fact]
    public void Backspace_GoesBack_OnlyInAnEmptyScope_OtherwiseItDeletes()
    {
        Assert.Equal(
            LauncherCommandKind.LeaveScope,
            LauncherKeyMap.ForSearchBox(Backspace, static () => null, new SearchBoxState(InScope: true, QueryIsEmpty: true)).Kind);
        Assert.Equal(
            LauncherCommand.NotHandled,
            LauncherKeyMap.ForSearchBox(Backspace, static () => null, new SearchBoxState(InScope: true, QueryIsEmpty: false)));
        Assert.Equal(
            LauncherCommand.NotHandled,
            LauncherKeyMap.ForSearchBox(Backspace, static () => null, new SearchBoxState(InScope: false, QueryIsEmpty: true)));
    }

    [Fact]
    public void EnterScope_IsTheLaunchersOwn_RunsOnEnter_AndKeepsTheLauncherOpen()
    {
        var actions = LauncherActions.Compose([LauncherActions.EnterScope], isFavorite: false);
        Assert.Equal(LauncherActions.EnterScope, actions[0]);
        Assert.True(LauncherActions.IsLauncherAction(LauncherActions.EnterScope));
        Assert.False(ActionPolicy.HidesLauncherFirst(LauncherActions.EnterScope));
        Assert.Equal(
            LauncherCommand.Run(LauncherActions.EnterScope),
            LauncherKeyMap.ForSearchBox(new HotkeyGesture(HotkeyModifiers.None, 0x0D), () => actions));
    }

    [Fact]
    public void IsEntry_OnlyForTheEntry()
    {
        Assert.True(ScopeEntries.IsEntry(ScopeEntries.EntryFor(_web, Maps)));
        Assert.False(ScopeEntries.IsEntry(new SearchResult("web", "weather", "Weather in Bern")));
        Assert.False(ScopeEntries.IsEntry(new SearchResult("web", ScopeEntries.LocalId(Maps), "Look-alike")));
    }

    // ----- Query entries: a shortcut into a scope with what was typed -----

    private static readonly SearchScope Files = new(
        "files", "Files", "Search files", "Search files", ["documents"], "files", QueryTitle: "Search files for “{0}”");

    private readonly Source _files = new("files", [Files], "Budget 2026.xlsx");

    [Fact]
    public void QueryEntry_ShowsOnEverySearch_BelowWhatMatched_WithoutAskingTheSource()
    {
        using var aggregator = new SearchAggregator([_apps, _files], static _ => false);

        aggregator.Search("paint");

        Assert.Equal(["Paint", "Search files for “paint”"], Titles(aggregator));
        Assert.Empty(_files.Queries);
        var entry = aggregator.Current.Results[^1];
        Assert.True(ScopeEntries.IsEntry(entry));
        Assert.Same(Files, ScopeEntries.ScopeOf(entry));
        Assert.Equal("paint", ScopeEntries.QueryOf(entry));
        Assert.Equal("files", entry.IconKey);
        Assert.False(entry.CanBeFavorite);
    }

    // A source registered after the scoped one that finds a result by a keyword: its title doesn't match, so it has
    // no score (like "wallpaper" finding the Background settings page).
    private sealed class KeywordOnly : ISearchProvider
    {
        public string Id => "settings";

        public string DisplayName => Id;

        public string Description => Id;

        public string Glyph => "";

        public event EventHandler? ResultsChanged { add { } remove { } }

        public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SearchResult>>([new SearchResult(Id, "background", "Background")]);

        public IReadOnlyList<ResultAction> GetActions(SearchResult result) => [];

        public string GetActionTitle(ResultAction action) => action.TitleKey;

        public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action) => throw new NotSupportedException();

        public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Fact]
    public void QueryEntry_ComesAfter_MatchesWithoutAScore_FromSourcesRegisteredLater()
    {
        using var aggregator = new SearchAggregator([_files, new KeywordOnly()], static _ => false);

        aggregator.Search("wallpaper");

        Assert.Equal(["Background", "Search files for “wallpaper”"], Titles(aggregator));
        Assert.Equal(["settings", "files"], aggregator.Current.Sections.Select(static s => s.ProviderId));
    }

    [Fact]
    public void QueryEntry_ShowsAlone_WhenNothingElseMatches_AndAfterTheScopesOwnEntry()
    {
        using var aggregator = new SearchAggregator([_apps, _files], static _ => false);

        aggregator.Search("  zzz  ");
        Assert.Equal(["Search files for “zzz”"], Titles(aggregator));

        aggregator.Search("documents");
        Assert.Equal(["Search files", "Search files for “documents”"], Titles(aggregator));
    }

    [Fact]
    public void QueryEntry_NotWithoutQuery_NorForScopesWithoutOne_NorWhenTheSourceIsOff()
    {
        using var aggregator = new SearchAggregator([_apps, _web, _files], static _ => false, isEnabled: id => id != "files");

        aggregator.Search("");
        Assert.DoesNotContain(Titles(aggregator), t => t.Contains('“', StringComparison.Ordinal));

        aggregator.Search("qqq");
        Assert.Empty(Titles(aggregator));

        Assert.Null(ScopeEntries.QueryEntryFor(_files, Files, "   "));
        Assert.Null(ScopeEntries.QueryEntryFor(_web, Maps, "bern"));
    }

    [Fact]
    public void QueryEntry_HasItsOwnId_AndPlainEntriesOpenTheScopeEmpty()
    {
        var entry = ScopeEntries.QueryEntryFor(_files, Files, "bud")!;

        Assert.Equal("<scope:files:query>", entry.LocalId);
        Assert.Equal(string.Empty, ScopeEntries.QueryOf(ScopeEntries.EntryFor(_files, Files)));
        Assert.Null(ScopeEntries.ScopeOf(new SearchResult("files", "<scope:files>", "Look-alike") { Data = new ScopeQuery(Files, "x") }));
    }
}
