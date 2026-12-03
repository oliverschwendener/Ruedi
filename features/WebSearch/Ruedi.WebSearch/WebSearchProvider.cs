using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Dispatching;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;
using Ruedi.Platform;
using Ruedi.WebSearch.Core;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Ruedi.WebSearch;

/// <summary>
/// Searches the web with Google, DuckDuckGo or Brave Search, each in a search of its own (<see cref="SearchScope"/>):
/// the main search lists "Search Google" and so on, one entry per engine the user turned on in the settings. Inside,
/// the first result searches for exactly what was typed, and the engine's suggestions follow. Only inside an engine's
/// search is anything sent to it: what is typed there, for its suggestions.
/// </summary>
/// <remarks>
/// The typed query shows right away; suggestions are fetched after a short pause in typing and announced with
/// <see cref="ResultsChanged"/>, so the launcher asks again and gets them from the cache. Enter therefore always
/// searches for what is in the search box, never for an earlier text.
/// </remarks>
public sealed class WebSearchProvider : ISearchProvider, IDisposable
{
    private static readonly TimeSpan FetchDelay = TimeSpan.FromMilliseconds(120);
    private static readonly HttpClient Http = CreateHttpClient();

    private readonly DispatcherQueue _dispatcherQueue;
    private readonly FeatureSettings _settings;
    private readonly ChecklistSetting _engines;

    // Suggestions by engine and query (UI thread only), and the newest ones per engine, shown while new ones load.
    private readonly Dictionary<(string Engine, string Query), IReadOnlyList<string>> _cache = [];
    private readonly Dictionary<string, IReadOnlyList<string>> _latest = [];
    private (string Engine, string Query)? _wanted;
    private CancellationTokenSource? _fetch;

    /// <summary>The ID the provider's results and settings are stored under.</summary>
    public const string ProviderId = WebSearchResults.ProviderId;

    /// <param name="settings">This feature's settings (<see cref="ProviderId"/>): which engines are offered, and which every main search suggests.</param>
    public WebSearchProvider(DispatcherQueue dispatcherQueue, FeatureSettings settings)
    {
        _dispatcherQueue = dispatcherQueue;
        _settings = settings;
        _engines = new ChecklistSetting(
            WebSearchResults.DisabledEnginesKey,
            Strings.Get("Setting_Engines"),
            Strings.Get("Setting_EnginesDescription"),
            [.. SearchEngine.All.Select(static e => new SettingOption(e.Id, e.Name))],
            new ChecklistSubSwitch(WebSearchResults.SuggestedEnginesKey, Strings.Get("Setting_Suggest"), WebSearchResults.SuggestedByDefault));
        _settings.Changed += (_, key) =>
        {
            if (key == _engines.Key || key == WebSearchResults.SuggestedEnginesKey)
            {
                ResultsChanged?.Invoke(this, EventArgs.Empty); // the main search's entries follow
            }
        };
    }

    public string Id => ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // Globe

    public IReadOnlyList<FeatureSetting> Settings => [_engines];

    /// <summary>One scope per engine the user has turned on, in the usual engine order; those suggested in the main search with a query title.</summary>
    public IReadOnlyList<SearchScope> Scopes
    {
        get
        {
            var title = Strings.Get("Scope_Title");
            var keywords = TitleKeywordSearch.ParseKeywords(Strings.Get("Scope_Keywords"));
            var queryTitle = Strings.Get("Scope_QueryTitle");
            return [.. SearchEngine.All
                .Where(e => _settings.IsChecked(_engines, e.Id))
                .Select(e => WebSearchResults.ScopeFor(e, title, keywords, _settings.IsSubSwitchOn(_engines, e.Id) ? queryTitle : null))];
        }
    }

    /// <summary>Suggestions arrived for what is typed, or the engines on offer changed.</summary>
    public event EventHandler? ResultsChanged;

    // Never asked in the main search: there, the engines' entries stand in for it.
    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SearchResult>>([]);

    public Task<IReadOnlyList<SearchResult>> QueryAsync(SearchScope scope, string query, CancellationToken cancellationToken)
    {
        if (SearchEngine.ById(scope.Id) is not { } engine)
        {
            return Task.FromResult<IReadOnlyList<SearchResult>>([]);
        }

        var typed = query.Trim();
        var key = (engine.Id, typed);
        if (typed.Length == 0)
        {
            _wanted = null;
#pragma warning disable CA1849 // Cancel only signals the fetch; nothing registered on its token blocks.
            _fetch?.Cancel();
#pragma warning restore CA1849
            return Task.FromResult<IReadOnlyList<SearchResult>>([]);
        }

        if (!_cache.TryGetValue(key, out var suggestions))
        {
            // Until the new ones arrive, the newest still fitting ones stay, so the list doesn't flicker.
            suggestions = _latest.TryGetValue(engine.Id, out var latest)
                ? [.. latest.Where(s => s.StartsWith(typed, StringComparison.CurrentCultureIgnoreCase))]
                : [];
            if (_wanted != key)
            {
                _wanted = key;
                Fetch(engine, typed);
            }
        }

        return Task.FromResult<IReadOnlyList<SearchResult>>(
            WebSearchResults.Search(engine, typed, suggestions, Strings.Get("SearchWith")));
    }

    /// <summary>Fetches suggestions after a pause in typing; a newer query cancels this one.</summary>
    private void Fetch(SearchEngine engine, string query)
    {
        _fetch?.Cancel();
        _fetch?.Dispose();
        _fetch = new CancellationTokenSource();
        var token = _fetch.Token;
        var url = engine.SuggestUrlFor(query, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        _ = Task.Run(async () =>
        {
            IReadOnlyList<string> suggestions;
            try
            {
                await Task.Delay(FetchDelay, token);
                suggestions = Suggestions.Parse(await Http.GetStringAsync(url, token), query);
            }
            catch (OperationCanceledException)
            {
                return; // typed on, or timed out: the typed query works without suggestions
            }
            catch (HttpRequestException ex)
            {
                Debug.WriteLine($"Suggestions from {engine.Name} failed: {ex.Message}");
                return;
            }

            _dispatcherQueue.TryEnqueue(() =>
            {
                if (_cache.Count > 200)
                {
                    _cache.Clear();
                }

                _cache[(engine.Id, query)] = suggestions;
                _latest[engine.Id] = suggestions;
                if (_wanted == (engine.Id, query))
                {
                    ResultsChanged?.Invoke(this, EventArgs.Empty);
                }
            });
        }, token);
    }

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        WebSearchResults.QueryOf(result) is null ? [] : WebSearchActions.All;

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (WebSearchResults.QueryOf(result) is not { } query)
        {
            return Task.FromResult(ActionOutcome.Failed);
        }

        try
        {
            return Task.FromResult(action switch
            {
                _ when action == WebSearchActions.Open => Open(query.Url),
                _ when action == WebSearchActions.CopyUrl => Copy(query.Url),
                _ => ActionOutcome.Failed,
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine($"Action {action.Id} failed for {query.Url}: {ex}");
            return Task.FromResult(ActionOutcome.Failed);
        }
    }

    private static ActionOutcome Open(string url)
    {
        if (!WebSearchActions.IsOpenable(url))
        {
            return ActionOutcome.Failed;
        }

        Foreground.AllowAny();
        using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        return ActionOutcome.Launched;
    }

    private static ActionOutcome Copy(string text)
    {
        ClipboardText.Set(text);
        return ActionOutcome.Copied;
    }

    /// <summary>An engine's entry and its results show the engine's icon (embedded, see the project file).</summary>
    public async Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken)
    {
        if (SearchEngine.ById(iconKey) is not { } engine
            || typeof(WebSearchProvider).Assembly.GetManifestResourceStream($"Ruedi.WebSearch.Assets.{engine.Id}.png") is not { } resource)
        {
            return null;
        }

        using (resource)
        {
            using var image = new MemoryStream();
            await resource.CopyToAsync(image, cancellationToken);
            return await DecodeAsync(image.ToArray(), size);
        }
    }

    /// <summary>A PNG scaled to <paramref name="size"/> pixels square.</summary>
    private static async Task<IconPixels?> DecodeAsync(byte[] image, int size)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(image.AsBuffer());
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)size,
                ScaledHeight = (uint)size,
                InterpolationMode = BitmapInterpolationMode.Fant,
            };
            var pixels = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                transform,
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.DoNotColorManage);
            return new IconPixels(size, size, pixels.DetachPixelData());
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or ArgumentException)
        {
            Debug.WriteLine($"Engine icon not decodable: {ex.Message}");
            return null;
        }
    }

    // A short timeout: a slow answer is worse than none, the typed query works without suggestions.
    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(3) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Ruedi");
        return client;
    }

    public void Dispose()
    {
        _fetch?.Cancel();
        _fetch?.Dispose();
    }
}
