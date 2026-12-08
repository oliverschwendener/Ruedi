using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;

namespace Ruedi.Tests;

/// <summary>
/// The aggregator: parallel queries, debounce, cancellation, cross-source ranking, favorites and sections.
/// Providers answer through <see cref="TaskCompletionSource{T}"/>s the test completes, so every step is deterministic.
/// </summary>
public sealed class SearchAggregatorTests : IDisposable
{
    private readonly SynchronizationContext? _previousContext = SynchronizationContext.Current;
    private readonly HashSet<string> _favorites = [];
    private readonly List<SearchSnapshot> _published = [];

    public SearchAggregatorTests()
    {
        // No context: awaits continue inline when the test completes a task, as they do on the UI thread.
        SynchronizationContext.SetSynchronizationContext(null);
    }

    public void Dispose() => SynchronizationContext.SetSynchronizationContext(_previousContext);

    /// <summary>A provider that answers right away by default, filtering its items by title.</summary>
    private sealed class FakeProvider(string id, params string[] titles) : ISearchProvider
    {
        public string Id => id;

        public string DisplayName => id;

        public string Description => id;

        public string Glyph => "";

        public TimeSpan QueryDelay { get; init; }

        public List<string> Queries { get; } = [];

        public List<CancellationToken> Tokens { get; } = [];

        public string[] Titles { get; set; } = titles;

        /// <summary>Set to answer later (or fail): the test completes the returned task.</summary>
        public Func<string, Task<IReadOnlyList<SearchResult>>>? Answer { get; set; }

        public event EventHandler? ResultsChanged;

        public void RaiseResultsChanged() => ResultsChanged?.Invoke(this, EventArgs.Empty);

        public SearchResult Result(string title) => new(id, title.ToLowerInvariant(), title);

        public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken)
        {
            Queries.Add(query);
            Tokens.Add(cancellationToken);
            return Answer?.Invoke(query) ?? Task.FromResult<IReadOnlyList<SearchResult>>(Matching(query));
        }

        private List<SearchResult> Matching(string query) =>
            Titles.Select(Result).Where(r => string.IsNullOrWhiteSpace(query) || SearchRanking.Score(query, r.Title) > 0).ToList();

        public IReadOnlyList<ResultAction> GetActions(SearchResult result) => [];

        public string GetActionTitle(ResultAction action) => action.TitleKey;

        public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action) => throw new NotSupportedException();

        public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private SearchAggregator Create(Func<TimeSpan, CancellationToken, Task>? delay = null, Action<ISearchProvider, Exception>? onError = null, params ISearchProvider[] providers)
    {
        var aggregator = new SearchAggregator(providers, _favorites.Contains, delay, onError);
        aggregator.Updated += (_, snapshot) => _published.Add(snapshot);
        return aggregator;
    }

    private static List<string> Titles(SearchSnapshot snapshot) => snapshot.Results.Select(static r => r.Title).ToList();

    private static List<(SearchSectionKind, string?)> Sections(SearchSnapshot snapshot) =>
        snapshot.Sections.Select(static s => (s.Kind, s.ProviderId)).ToList();

    // ----- Composition -----

    [Fact]
    public void InstantProviders_PublishOneCompleteSnapshot_BeforeSearchReturns()
    {
        var apps = new FakeProvider("apps", "Calculator", "Calendar", "Camera");
        using var aggregator = Create(providers: apps);

        aggregator.Search("cal");

        var snapshot = Assert.Single(_published);
        Assert.True(snapshot.IsComplete);
        Assert.Equal("cal", snapshot.Query);
        Assert.Equal(["Calculator", "Calendar"], Titles(snapshot));
    }

    [Fact]
    public void SingleSource_WithoutFavorites_HasOneSourceSection()
    {
        var apps = new FakeProvider("apps", "Calculator", "Camera");
        using var aggregator = Create(providers: apps);

        aggregator.Search("");

        Assert.Equal([(SearchSectionKind.Source, "apps")], Sections(aggregator.Current));
    }

    [Fact]
    public void Favorites_ComeFirst_AcrossSources_RankedByMatch()
    {
        var apps = new FakeProvider("apps", "GitHub Desktop", "Git Bash", "Paint");
        var bookmarks = new FakeProvider("bookmarks", "GitHub", "Gmail");
        _favorites.Add(apps.Result("GitHub Desktop").Id);
        _favorites.Add(bookmarks.Result("GitHub").Id);
        using var aggregator = Create(providers: [apps, bookmarks]);

        aggregator.Search("github");

        var snapshot = aggregator.Current;
        Assert.Equal([(SearchSectionKind.Favorites, null)], Sections(snapshot));
        // Exact match beats prefix match, whichever source it comes from.
        Assert.Equal(["GitHub", "GitHub Desktop"], Titles(snapshot));
    }

    [Fact]
    public void WithoutQuery_FavoritesAreAlphabetical_SourcesKeepRegistrationOrder()
    {
        var apps = new FakeProvider("apps", "Zoom", "Calculator");
        var bookmarks = new FakeProvider("bookmarks", "Azure Portal", "GitHub");
        _favorites.Add(apps.Result("Zoom").Id);
        _favorites.Add(bookmarks.Result("GitHub").Id);
        using var aggregator = Create(providers: [apps, bookmarks]);

        aggregator.Search("");

        var snapshot = aggregator.Current;
        Assert.Equal(
            [(SearchSectionKind.Favorites, null), (SearchSectionKind.Source, "apps"), (SearchSectionKind.Source, "bookmarks")],
            Sections(snapshot));
        // Favorites alphabetical; each source in its own order.
        Assert.Equal(["GitHub", "Zoom", "Calculator", "Azure Portal"], Titles(snapshot));
    }

    [Fact]
    public void WithQuery_TheSectionWithTheBestMatchLeads()
    {
        var apps = new FakeProvider("apps", "Microsoft Teams", "Terminal");
        var bookmarks = new FakeProvider("bookmarks", "Teams", "Tech news");
        using var aggregator = Create(providers: [apps, bookmarks]);

        aggregator.Search("teams");

        // "Teams" (exact) beats "Microsoft Teams" (word prefix): bookmarks first, though registered second.
        Assert.Equal([(SearchSectionKind.Source, "bookmarks"), (SearchSectionKind.Source, "apps")], Sections(aggregator.Current));
        Assert.Equal(["Teams", "Microsoft Teams"], Titles(aggregator.Current));
    }

    [Fact]
    public void WithinASource_TitleMatchesRankFirst_ThenWhatTheProviderMatchedOtherwise()
    {
        // A file search can match on the path; those results stay, after the title matches, in provider order.
        var files = new FakeProvider("files");
        files.Answer = _ => Task.FromResult<IReadOnlyList<SearchResult>>(
            [files.Result("notes.txt"), files.Result("report.docx"), files.Result("Report 2025.xlsx"), files.Result("todo.md")]);
        using var aggregator = Create(providers: files);

        aggregator.Search("report");

        Assert.Equal(["report.docx", "Report 2025.xlsx", "notes.txt", "todo.md"], Titles(aggregator.Current));
    }

    [Fact]
    public void Recompose_ReSortsAfterAFavoriteChange_WithoutQueryingAgain()
    {
        var apps = new FakeProvider("apps", "Calculator", "Camera");
        using var aggregator = Create(providers: apps);
        aggregator.Search("");

        _favorites.Add(apps.Result("Camera").Id);
        aggregator.Recompose();

        Assert.Single(apps.Queries);
        Assert.Equal(["Camera", "Calculator"], Titles(aggregator.Current));
        Assert.Equal(SearchSectionKind.Favorites, aggregator.Current.Sections[0].Kind);
    }

    // ----- One list (ResultGrouping.Flat) -----

    [Fact]
    public void Flat_WithQuery_RanksEverySourceTogether_TiesInRegistrationOrder()
    {
        var apps = new FakeProvider("apps", "Microsoft Teams", "Teamviewer");
        var bookmarks = new FakeProvider("bookmarks", "Teams", "Tech news");
        using var aggregator = Create(providers: [apps, bookmarks]);
        aggregator.Grouping = ResultGrouping.Flat;

        aggregator.Search("team");

        // Grouped, both apps would come before "Teams"; in one list, the prefix match "Teams" beats "Microsoft Teams".
        Assert.Equal([(SearchSectionKind.All, null)], Sections(aggregator.Current));
        Assert.Equal(["Teamviewer", "Teams", "Microsoft Teams"], Titles(aggregator.Current));
    }

    [Fact]
    public void Flat_FavoritesKeepTheirOwnSection_AtTheTop()
    {
        var apps = new FakeProvider("apps", "GitHub Desktop", "Git Bash");
        var bookmarks = new FakeProvider("bookmarks", "GitHub", "Gitea");
        _favorites.Add(apps.Result("Git Bash").Id);
        using var aggregator = Create(providers: [apps, bookmarks]);
        aggregator.Grouping = ResultGrouping.Flat;

        aggregator.Search("git");

        Assert.Equal([(SearchSectionKind.Favorites, null), (SearchSectionKind.All, null)], Sections(aggregator.Current));
        Assert.Equal(["Git Bash", "GitHub Desktop", "GitHub", "Gitea"], Titles(aggregator.Current));
    }

    [Fact]
    public void Flat_WithoutQuery_ListsTheSourcesOneAfterTheOther_EachInItsOwnOrder()
    {
        var apps = new FakeProvider("apps", "Zoom", "Calculator");
        var bookmarks = new FakeProvider("bookmarks", "Azure Portal", "GitHub");
        using var aggregator = Create(providers: [apps, bookmarks]);
        aggregator.Grouping = ResultGrouping.Flat;

        aggregator.Search("");

        Assert.Equal([(SearchSectionKind.All, null)], Sections(aggregator.Current));
        Assert.Equal(["Zoom", "Calculator", "Azure Portal", "GitHub"], Titles(aggregator.Current));
    }

    [Fact]
    public void Flat_FallbacksComeAfterEveryMatch()
    {
        var web = new FakeProvider("web");
        web.Answer = _ => Task.FromResult<IReadOnlyList<SearchResult>>([web.Result("Search the web") with { IsFallback = true }]);
        var apps = new FakeProvider("apps", "Paint");
        using var aggregator = Create(providers: [web, apps]);
        aggregator.Grouping = ResultGrouping.Flat;

        aggregator.Search("paint");

        Assert.Equal(["Paint", "Search the web"], Titles(aggregator.Current));
    }

    [Fact]
    public void Flat_NoResults_NoSection()
    {
        var apps = new FakeProvider("apps", "Paint");
        using var aggregator = Create(providers: apps);
        aggregator.Grouping = ResultGrouping.Flat;

        aggregator.Search("zzz");

        Assert.Empty(aggregator.Current.Sections);
    }

    [Fact]
    public void ChangingTheGrouping_AppliesOnRecompose_WithoutQueryingAgain()
    {
        var apps = new FakeProvider("apps", "Calculator");
        var bookmarks = new FakeProvider("bookmarks", "Calendar");
        using var aggregator = Create(providers: [apps, bookmarks]);
        aggregator.Search("cal");
        Assert.Equal([(SearchSectionKind.Source, "apps"), (SearchSectionKind.Source, "bookmarks")], Sections(aggregator.Current));

        aggregator.Grouping = ResultGrouping.Flat;
        aggregator.Recompose();

        Assert.Single(apps.Queries);
        Assert.Equal([(SearchSectionKind.All, null)], Sections(aggregator.Current));
    }

    // ----- Async behavior -----

    [Fact]
    public void SlowProvider_JoinsWhenItAnswers()
    {
        var apps = new FakeProvider("apps", "GitHub Desktop");
        var files = new FakeProvider("files");
        var answer = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
        files.Answer = _ => answer.Task;
        using var aggregator = Create(providers: [apps, files]);

        aggregator.Search("git");
        var first = Assert.Single(_published);
        Assert.False(first.IsComplete);
        Assert.Equal(["GitHub Desktop"], Titles(first));

        answer.SetResult([files.Result("github.txt")]);

        Assert.Equal(2, _published.Count);
        Assert.True(aggregator.Current.IsComplete);
        Assert.Equal(["GitHub Desktop", "github.txt"], Titles(aggregator.Current));
    }

    [Fact]
    public void PendingProvider_KeepsItsPreviousResults_OnlyWhereTheyStillMatch()
    {
        var files = new FakeProvider("files");
        var answers = new Queue<TaskCompletionSource<IReadOnlyList<SearchResult>>>();
        files.Answer = _ =>
        {
            var tcs = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
            answers.Enqueue(tcs);
            return tcs.Task;
        };
        using var aggregator = Create(providers: files);
        aggregator.Search("re");
        answers.Dequeue().SetResult([files.Result("readme.md"), files.Result("report.docx")]);

        aggregator.Search("rep");

        // While "rep" is pending: report.docx still matches and stays; readme.md would only flicker.
        Assert.False(aggregator.Current.IsComplete);
        Assert.Equal(["report.docx"], Titles(aggregator.Current));
    }

    [Fact]
    public void NewerQuery_CancelsTheOlderOne_AndItsLateAnswerIsIgnored()
    {
        var files = new FakeProvider("files");
        var answers = new List<TaskCompletionSource<IReadOnlyList<SearchResult>>>();
        files.Answer = _ =>
        {
            var tcs = new TaskCompletionSource<IReadOnlyList<SearchResult>>();
            answers.Add(tcs);
            return tcs.Task;
        };
        using var aggregator = Create(providers: files);

        aggregator.Search("a");
        aggregator.Search("ab");
        Assert.True(files.Tokens[0].IsCancellationRequested);
        Assert.False(files.Tokens[1].IsCancellationRequested);

        answers[1].SetResult([files.Result("abc")]);
        answers[0].SetResult([files.Result("a stale result")]);

        Assert.Equal("ab", aggregator.Current.Query);
        Assert.Equal(["abc"], Titles(aggregator.Current));
        Assert.True(aggregator.Current.IsComplete);
    }

    [Fact]
    public void Debounce_WaitsBeforeQuerying_AndANewKeystrokeCancelsTheWait()
    {
        var delays = new List<(TimeSpan Duration, CancellationToken Token, TaskCompletionSource Done)>();
        Task Delay(TimeSpan duration, CancellationToken token)
        {
            var done = new TaskCompletionSource();
            token.Register(() => done.TrySetCanceled(token));
            delays.Add((duration, token, done));
            return done.Task;
        }

        var files = new FakeProvider("files", "report.docx") { QueryDelay = TimeSpan.FromMilliseconds(150) };
        var apps = new FakeProvider("apps", "Remote Desktop");
        using var aggregator = Create(delay: Delay, providers: [apps, files]);

        aggregator.Search("r");
        aggregator.Search("re");

        // Apps answered both keystrokes at once; files waited and was never asked for "r".
        Assert.Equal(["r", "re"], apps.Queries);
        Assert.Empty(files.Queries);
        Assert.Equal(2, delays.Count);
        Assert.All(delays, static d => Assert.Equal(TimeSpan.FromMilliseconds(150), d.Duration));
        Assert.True(delays[0].Token.IsCancellationRequested);
        Assert.False(aggregator.Current.IsComplete);

        delays[1].Done.SetResult();

        Assert.Equal(["re"], files.Queries);
        Assert.True(aggregator.Current.IsComplete);
        Assert.Equal(["Remote Desktop", "report.docx"], Titles(aggregator.Current));
    }

    [Fact]
    public void Debounce_DoesNotDelayTheEmptyQuery()
    {
        var files = new FakeProvider("files", "report.docx") { QueryDelay = TimeSpan.FromSeconds(1) };
        using var aggregator = Create(delay: static (_, _) => throw new InvalidOperationException("no delay expected"), providers: files);

        aggregator.Search("");

        Assert.True(aggregator.Current.IsComplete);
        Assert.Equal(["report.docx"], Titles(aggregator.Current));
    }

    [Fact]
    public void FailingProvider_CountsAsEmpty_AndIsReported()
    {
        var apps = new FakeProvider("apps", "Calculator");
        var broken = new FakeProvider("broken") { Answer = _ => Task.FromException<IReadOnlyList<SearchResult>>(new IOException("index offline")) };
        var errors = new List<(ISearchProvider Provider, Exception Error)>();
        using var aggregator = Create(onError: (p, e) => errors.Add((p, e)), providers: [broken, apps]);

        aggregator.Search("calc");

        Assert.True(aggregator.Current.IsComplete);
        Assert.Equal(["Calculator"], Titles(aggregator.Current));
        var error = Assert.Single(errors);
        Assert.Same(broken, error.Provider);
        Assert.IsType<IOException>(error.Error);
    }

    [Fact]
    public void ProviderChange_RunsTheCurrentQueryAgain()
    {
        var apps = new FakeProvider("apps", "Calculator");
        using var aggregator = Create(providers: apps);
        aggregator.Search("ca");

        apps.Titles = ["Calculator", "Camera"];
        apps.RaiseResultsChanged();

        Assert.Equal(["ca", "ca"], apps.Queries);
        Assert.Equal(["Calculator", "Camera"], Titles(aggregator.Current));
    }

    [Fact]
    public void DisabledProvider_IsNotQueried_AndItsResultsDisappear()
    {
        var apps = new FakeProvider("apps", "Calculator");
        var bookmarks = new FakeProvider("bookmarks", "Calendar");
        var disabled = new HashSet<string>();
        using var aggregator = new SearchAggregator([apps, bookmarks], _favorites.Contains, isEnabled: id => !disabled.Contains(id));
        aggregator.Search("ca");
        Assert.Equal(["Calculator", "Calendar"], Titles(aggregator.Current));

        disabled.Add("bookmarks");
        aggregator.Search("ca");

        Assert.Equal(["Calculator"], Titles(aggregator.Current));
        Assert.Single(bookmarks.Queries);
        Assert.True(aggregator.Current.IsComplete);

        // Its data changing doesn't query anything while it's off.
        bookmarks.RaiseResultsChanged();
        Assert.Equal(2, apps.Queries.Count);

        disabled.Clear();
        aggregator.Search("ca");
        Assert.Equal(["Calculator", "Calendar"], Titles(aggregator.Current));
    }

    [Fact]
    public void ResultWithOwnScore_RanksByIt_AboveAnExactTitleMatch()
    {
        var apps = new FakeProvider("apps", "84");
        var calculator = new FakeProvider("calculator")
        {
            Answer = _ => Task.FromResult<IReadOnlyList<SearchResult>>(
                [new SearchResult("calculator", "answer", "84") { Score = SearchRanking.AnswerScore }]),
        };
        using var aggregator = Create(providers: [apps, calculator]);

        aggregator.Search("12*7");
        Assert.Equal([(SearchSectionKind.Source, "calculator")], Sections(aggregator.Current));

        aggregator.Search("84"); // an exact title match still ranks below the answer
        Assert.Equal(
            [(SearchSectionKind.Source, "calculator"), (SearchSectionKind.Source, "apps")],
            Sections(aggregator.Current));
    }

    [Fact]
    public void ResultThatCantBeFavorite_StaysInItsSource_EvenIfItsIdIsAFavorite()
    {
        var calculator = new FakeProvider("calculator")
        {
            Answer = _ => Task.FromResult<IReadOnlyList<SearchResult>>(
                [new SearchResult("calculator", "answer", "84") { CanBeFavorite = false }]),
        };
        _favorites.Add("calculator:answer");
        using var aggregator = Create(providers: calculator);

        aggregator.Search("12*7");

        Assert.Equal([(SearchSectionKind.Source, "calculator")], Sections(aggregator.Current));
    }

    [Fact]
    public void Dispose_StopsListeningToProviders()
    {
        var apps = new FakeProvider("apps", "Calculator");
        var aggregator = Create(providers: apps);
        aggregator.Search("");
        aggregator.Dispose();

        apps.RaiseResultsChanged();

        Assert.Single(apps.Queries);
    }
}
