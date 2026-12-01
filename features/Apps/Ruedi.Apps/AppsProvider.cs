using Microsoft.UI.Dispatching;
using Ruedi.Apps.Core;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Platform;

namespace Ruedi.Apps;

/// <summary>
/// Installed apps (classic and Store), as listed in Start's "All apps". Small and in memory: the list is loaded
/// once and again whenever apps are installed, removed or updated.
/// </summary>
public sealed class AppsProvider : ISearchProvider, IDisposable
{
    private readonly AppCatalog _catalog;
    private Task<IReadOnlyList<SearchResult>>? _snapshot;

    public AppsProvider(DispatcherQueue dispatcherQueue)
    {
        _catalog = new AppCatalog(dispatcherQueue);
        _catalog.AppsChanged += (_, _) =>
        {
            _snapshot = null;
            ResultsChanged?.Invoke(this, EventArgs.Empty);
        };
    }

    public string Id => AppResults.ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // AllApps

    public event EventHandler? ResultsChanged;

    public async Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken)
    {
        var snapshot = _snapshot ??= LoadAsync();
        IReadOnlyList<SearchResult> all;
        try
        {
            all = await snapshot;
        }
        catch
        {
            // Don't keep a failed load around; the next query tries again.
            if (_snapshot == snapshot)
            {
                _snapshot = null;
            }

            throw;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return string.IsNullOrWhiteSpace(query) ? all : SearchRanking.Filter(all, query, static r => r.Title);
    }

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        AppResults.TargetOf(result) is { } app ? AppActions.For(app) : [];

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action) =>
        AppResults.TargetOf(result) is { } app
            ? AppActionRunner.RunAsync(action, app)
            : Task.FromResult(ActionOutcome.Failed);

    public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
        _catalog.LoadIconAsync(iconKey, size);

    private async Task<IReadOnlyList<SearchResult>> LoadAsync()
    {
        var apps = await _catalog.LoadAppsAsync();
        // Alphabetical: what the list shows without a search term.
        return SearchRanking.Filter(apps.Select(AppResults.ToResult), null, static r => r.Title);
    }

    public void Dispose() => _catalog.Dispose();
}
