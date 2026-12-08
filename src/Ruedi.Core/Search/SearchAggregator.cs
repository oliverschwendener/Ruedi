namespace Ruedi.Core.Search;

/// <summary>
/// Runs a query against every provider and composes what the result list shows (<see cref="SearchSnapshot"/>):
/// providers are queried in parallel, each after its own <see cref="ISearchProvider.QueryDelay"/> (debounce), and a
/// newer query cancels the older one. Results are ranked across sources with <see cref="SearchRanking"/>: favorites
/// first, then one section per source, the section with the best match first, or (<see cref="Grouping"/>) one list
/// of all of them, best match first.
/// </summary>
/// <remarks>
/// Single-threaded: call it on the UI thread; awaits resume there. When every provider answers synchronously (an
/// in-memory source like apps), <see cref="Search"/> publishes the finished snapshot before it returns, so typing
/// never shows an intermediate state. Slower providers publish again as they answer; until then their results for
/// the previous query stay visible if they still match, so the list doesn't flicker.
/// </remarks>
public sealed class SearchAggregator : IDisposable
{
    private readonly IReadOnlyList<ISearchProvider> _providers;
    private readonly Func<string, bool> _isFavorite;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;
    private readonly Action<ISearchProvider, Exception>? _onError;
    private readonly Func<string, bool> _isEnabled;
    private readonly Func<string, bool> _isHidden;

    // Latest answer per provider, and which providers still owe one for the current query.
    private readonly Dictionary<string, IReadOnlyList<SearchResult>> _answers = [];
    private readonly HashSet<string> _pending = [];
    private CancellationTokenSource? _cancellation;
    private int _generation;
    private bool _starting;

    /// <param name="isFavorite">Whether a result ID (<see cref="SearchResult.Id"/>) is a favorite.</param>
    /// <param name="delay">Waits out a provider's debounce; <see cref="Task.Delay(TimeSpan, CancellationToken)"/> by default.</param>
    /// <param name="onError">Told about a provider that failed; its results are treated as empty.</param>
    /// <param name="isEnabled">
    /// Whether a provider (by ID) takes part; a disabled one isn't queried and shows nothing. All by default. After
    /// it changes, call <see cref="Search"/> again.
    /// </param>
    /// <param name="isHidden">
    /// Whether the user hid a result ID: it never shows. Only for results that last (<see cref="SearchResult.CanBeFavorite"/>).
    /// None by default. After it changes, call <see cref="Recompose"/>.
    /// </param>
    public SearchAggregator(
        IReadOnlyList<ISearchProvider> providers,
        Func<string, bool> isFavorite,
        Func<TimeSpan, CancellationToken, Task>? delay = null,
        Action<ISearchProvider, Exception>? onError = null,
        Func<string, bool>? isEnabled = null,
        Func<string, bool>? isHidden = null)
    {
        _isEnabled = isEnabled ?? (static _ => true);
        _isHidden = isHidden ?? (static _ => false);
        _providers = providers;
        _isFavorite = isFavorite;
        _delay = delay ?? Task.Delay;
        _onError = onError;
        foreach (var provider in providers)
        {
            provider.ResultsChanged += OnProviderResultsChanged;
        }
    }

    /// <summary>
    /// How the main search arranges what isn't a favorite: a section per source (the default) or one list. A scope
    /// asks one source, so it always shows that source's section. After it changes, call <see cref="Recompose"/>.
    /// </summary>
    public ResultGrouping Grouping { get; set; } = ResultGrouping.BySource;

    /// <summary>The query of the latest <see cref="Search"/>.</summary>
    public string Query { get; private set; } = string.Empty;

    /// <summary>
    /// The provider whose scope is shown (<see cref="SearchScope"/>), or null for the main search. Changed with
    /// <see cref="SetScope"/>; the next <see cref="Search"/> asks the sources of the new place.
    /// </summary>
    public string? ScopeId => _scope?.ProviderId;

    /// <summary>The scope shown (one of <see cref="ScopeId"/>'s <see cref="ISearchProvider.Scopes"/>), or null for the main search.</summary>
    public SearchScope? Scope => _scope?.Scope;

    /// <summary>Where the search is: a provider's scope, or null for the main search. One value, so the two always agree.</summary>
    private (string ProviderId, SearchScope Scope)? _scope;

    /// <summary>
    /// Switches to <paramref name="scope"/> of the provider <paramref name="providerId"/>, or back to the main search
    /// when either is null. What was shown is dropped, so nothing of the other place lingers; call <see cref="Search"/> next.
    /// </summary>
    public void SetScope(string? providerId, SearchScope? scope)
    {
        _scope = providerId is not null && scope is not null ? (providerId, scope) : null;
        _answers.Clear();
    }

    /// <summary>The latest published snapshot.</summary>
    public SearchSnapshot Current { get; private set; } = SearchSnapshot.Empty;

    /// <summary>Raised with every new snapshot.</summary>
    public event EventHandler<SearchSnapshot>? Updated;

    /// <summary>Starts a query; cancels the previous one. Publishes at least once (synchronously if it can).</summary>
    public void Search(string query)
    {
        Query = query;
        var generation = ++_generation;
        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;

        _pending.Clear();
        _starting = true;
        try
        {
            var enabled = new List<ISearchProvider>(_providers.Count);
            foreach (var provider in _providers)
            {
                if (!_isEnabled(provider.Id) || (ScopeId is not null && provider.Id != ScopeId))
                {
                    _answers.Remove(provider.Id);
                }
                else if (ScopeId is null && provider.Scopes is { Count: > 0 } scopes)
                {
                    // A source with searches of its own isn't asked here; their entries stand in for it.
                    _answers[provider.Id] = ScopeEntries.Search(provider, scopes, query);
                }
                else
                {
                    enabled.Add(provider);
                    _pending.Add(provider.Id);
                }
            }

            foreach (var provider in enabled)
            {
                _ = QueryProviderAsync(provider, Scope, query, generation, token);
            }
        }
        finally
        {
            _starting = false;
        }

        Publish();
    }

    /// <summary>
    /// Composes the current answers again without querying, e.g. after a favorite was added: the list re-sorts
    /// right away.
    /// </summary>
    public void Recompose() => Publish();

    private async Task QueryProviderAsync(
        ISearchProvider provider, SearchScope? scope, string query, int generation, CancellationToken token)
    {
        try
        {
            if (provider.QueryDelay > TimeSpan.Zero && !string.IsNullOrWhiteSpace(query))
            {
                await _delay(provider.QueryDelay, token);
            }

            var results = scope is null ? await provider.QueryAsync(query, token) : await provider.QueryAsync(scope, query, token);
            if (generation == _generation)
            {
                _answers[provider.Id] = results;
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer query took over.
        }
#pragma warning disable CA1031 // One failing source must not take the others (or the launcher) down.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (generation == _generation)
            {
                _answers[provider.Id] = [];
                _onError?.Invoke(provider, ex);
            }
        }
        finally
        {
            if (generation == _generation && _pending.Remove(provider.Id) && !_starting)
            {
                Publish();
            }
        }
    }

    private void OnProviderResultsChanged(object? sender, EventArgs e)
    {
        // A disabled provider's data doesn't show, so its changes don't either; inside a scope, only its source's do.
        // In the main search, a source with scopes may have changed them (which engines it offers): its entries follow.
        if (sender is not ISearchProvider provider
            || (_isEnabled(provider.Id) && (ScopeId is null || provider.Id == ScopeId)))
        {
            Search(Query);
        }
    }

    private void Publish()
    {
        var grouping = ScopeId is null ? Grouping : ResultGrouping.BySource;
        Current = Compose(Query, _providers, _answers, _pending, _isFavorite, _isHidden, grouping);
        Updated?.Invoke(this, Current);
    }

    /// <summary>
    /// The ranking and sectioning rules, separate from the async plumbing. <paramref name="pending"/> providers
    /// haven't answered <paramref name="query"/> yet: their previous answer counts only where it still matches.
    /// </summary>
    internal static SearchSnapshot Compose(
        string query,
        IReadOnlyList<ISearchProvider> providers,
        IReadOnlyDictionary<string, IReadOnlyList<SearchResult>> answers,
        IReadOnlySet<string> pending,
        Func<string, bool> isFavorite,
        Func<string, bool>? isHidden = null,
        ResultGrouping grouping = ResultGrouping.BySource)
    {
        isHidden ??= static _ => false;
        var hasQuery = !string.IsNullOrWhiteSpace(query);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var favorites = new List<(SearchResult Result, int Score)>();
        var sources = new List<(string ProviderId, int Order, List<(SearchResult Result, int Score)> Results)>();

        for (var order = 0; order < providers.Count; order++)
        {
            var provider = providers[order];
            if (!answers.TryGetValue(provider.Id, out var answer))
            {
                continue;
            }

            var stale = pending.Contains(provider.Id);
            var own = new List<(SearchResult Result, int Score)>();
            foreach (var result in answer)
            {
                var id = result.Id; // built from its parts on every read
                var score = hasQuery ? result.Score ?? SearchRanking.Score(query, result.Title) : 0;
                // A stale answer was for another query: keep only what still matches, so nothing jumps in and out.
                // Hidden results never show; one-off results (a calculation) can't be hidden.
                if ((stale && hasQuery && score == 0) || (result.CanBeFavorite && isHidden(id)) || !seen.Add(id))
                {
                    continue;
                }

                (result.CanBeFavorite && isFavorite(id) ? favorites : own).Add((result, score));
            }

            // Best title match first; the provider's own order breaks ties and ranks what it matched otherwise
            // (e.g. by path). Fallbacks (shortcuts offered on every search) after all of it. List.Sort isn't stable,
            // so order by index explicitly.
            var ranked = own
                .Select(static (r, i) => (r.Result, r.Score, Index: i))
                .OrderBy(static r => r.Result.IsFallback)
                .ThenByDescending(static r => r.Score)
                .ThenBy(static r => r.Index)
                .Select(static r => (r.Result, r.Score))
                .ToList();
            if (ranked.Count > 0)
            {
                sources.Add((provider.Id, order, ranked));
            }
        }

        var sections = new List<SearchSection>();
        if (favorites.Count > 0)
        {
            var orderedFavorites = favorites
                .OrderByDescending(static f => f.Score)
                .ThenBy(static f => f.Result.Title, StringComparer.CurrentCultureIgnoreCase)
                .Select(static f => f.Result)
                .ToList();
            sections.Add(new SearchSection(SearchSectionKind.Favorites, null, orderedFavorites));
        }

        if (grouping == ResultGrouping.Flat)
        {
            // One list, ranked like the sections are: best match first, then the sources' registration order, then
            // each source's own order. Without a query, that's every source's list after the other. Fallbacks last.
            var all = sources
                .SelectMany(static s => s.Results.Select((r, i) => (r.Result, r.Score, s.Order, Index: i)))
                .OrderBy(static r => r.Result.IsFallback)
                .ThenByDescending(r => hasQuery ? r.Score : 0)
                .ThenBy(static r => r.Order)
                .ThenBy(static r => r.Index)
                .Select(static r => r.Result)
                .ToList();
            if (all.Count > 0)
            {
                sections.Add(new SearchSection(SearchSectionKind.All, null, all));
            }

            return new SearchSnapshot(
                query,
                sections.SelectMany(static s => s.Results).ToList(),
                sections,
                IsComplete: pending.Count == 0);
        }

        // Without a query, sources keep their registration order; with one, the best match leads. A section of
        // fallbacks only comes after every section with a match, even one whose matches have no score (keywords).
        foreach (var source in sources
            .OrderBy(static s => s.Results[0].Result.IsFallback)
            .ThenByDescending(s => hasQuery ? s.Results[0].Score : 0)
            .ThenBy(static s => s.Order))
        {
            sections.Add(new SearchSection(
                SearchSectionKind.Source, source.ProviderId, source.Results.ConvertAll(static r => r.Result)));
        }

        return new SearchSnapshot(
            query,
            sections.SelectMany(static s => s.Results).ToList(),
            sections,
            IsComplete: pending.Count == 0);
    }

    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.ResultsChanged -= OnProviderResultsChanged;
        }

        _cancellation?.Cancel();
        _cancellation?.Dispose();
        _cancellation = null;
    }
}
