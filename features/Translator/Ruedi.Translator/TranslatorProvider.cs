using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http.Headers;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;
using Ruedi.Platform;
using Ruedi.Translator.Core;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Ruedi.Translator;

/// <summary>
/// Translates with DeepL, in a search of its own (<see cref="SearchScope"/>): the main search lists "Translate with
/// DeepL", which opens it. There, what is typed is translated into the language picked in the header (Ctrl+L; the
/// Windows display language at first), and DeepL detects the source language. Needs the user's DeepL API key (free
/// for 500,000 characters a month), entered on the source's settings page and kept in Windows' credential store;
/// until then, the scope shows a hint that opens that page. Only inside the scope is anything sent to DeepL, after a
/// short pause in typing.
/// </summary>
public sealed class TranslatorProvider : ISearchProvider
{
    private static readonly HttpClient Http = CreateHttpClient();

    private readonly FeatureSettings _settings;
    private readonly SecretSetting _apiKey;
    private readonly ChoiceSetting _defaultSource;
    private readonly ChoiceSetting _defaultTarget;

    // The latest translations by text and target, so picking a language back or retyping doesn't ask again.
    private readonly Dictionary<(string Text, string? Source, string Target), Translation> _cache = [];
    private readonly object _cacheLock = new();

    /// <summary>The ID the provider's results and settings are stored under.</summary>
    public const string ProviderId = TranslatorResults.ProviderId;

    /// <param name="settings">This feature's settings (<see cref="ProviderId"/>): the API key and the default languages.</param>
    public TranslatorProvider(FeatureSettings settings)
    {
        _settings = settings;
        _apiKey = new SecretSetting(
            "apiKey",
            Strings.Get("Setting_ApiKey"),
            Strings.Get("Setting_ApiKeyDescription"),
            "https://www.deepl.com/your-account/keys",
            Strings.Get("Setting_ApiKeyLink"));
        _defaultSource = new ChoiceSetting(
            TranslatorDefaults.SourceSettingKey,
            Strings.Get("Setting_DefaultSource"),
            Strings.Get("Setting_DefaultSourceDescription"),
            TranslatorDefaults.SourceOptions(Strings.Get("DetectLanguage")),
            SourceLanguages.Detect);
        _defaultTarget = new ChoiceSetting(
            TranslatorDefaults.TargetSettingKey,
            Strings.Get("Setting_DefaultTarget"),
            Strings.Get("Setting_DefaultTargetDescription"),
            TranslatorDefaults.TargetSettingOptions(Strings.Get("WindowsLanguage"), CultureInfo.CurrentUICulture),
            TranslatorDefaults.WindowsLanguage);
        _settings.Changed += (_, key) =>
        {
            if (key == _apiKey.Key)
            {
                ResultsChanged?.Invoke(this, EventArgs.Empty); // the hint goes away, or comes back
            }
        };
    }

    public string Id => ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // LocaleLanguage

    public IReadOnlyList<FeatureSetting> Settings => [_apiKey, _defaultSource, _defaultTarget];

    public IReadOnlyList<SearchScope> Scopes =>
    [
        TranslatorResults.Scope(
            Strings.Get("Scope_Title"),
            Strings.Get("Scope_Placeholder"),
            TitleKeywordSearch.ParseKeywords(Strings.Get("Scope_Keywords")),
            Strings.Get("SourceLanguage"),
            Strings.Get("DetectLanguage"),
            Strings.Get("TargetLanguage"),
            // The settings' defaults; read each time, so a changed setting applies the next time the translator opens.
            TranslatorDefaults.TargetFor(_settings.GetChoice(_defaultTarget), CultureInfo.CurrentUICulture),
            _settings.GetChoice(_defaultSource)),
    ];

    // A request costs a round trip and counts against the user's monthly characters: wait for a pause in typing.
    public TimeSpan QueryDelay => TimeSpan.FromMilliseconds(350);

    /// <summary>The API key was entered or removed.</summary>
    public event EventHandler? ResultsChanged;

    // Never asked in the main search: its entry stands in for it.
    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SearchResult>>([]);

    public async Task<IReadOnlyList<SearchResult>> QueryAsync(SearchScope scope, string query, CancellationToken cancellationToken)
    {
        if (_settings.GetSecret(_apiKey) is not { } apiKey)
        {
            // Shown right away, also before anything is typed: there's nothing to translate with yet.
            return [TranslatorResults.ToResult(Hint(TranslationProblem.MissingKey))];
        }

        var text = query.Trim();
        if (text.Length == 0 || TargetLanguages.ByCode(scope.ValueOf(TranslatorResults.TargetChoiceId)) is not { } target)
        {
            return [];
        }

        // Null for "detect the language" (the default).
        var source = SourceLanguages.ByCode(scope.ValueOf(TranslatorResults.SourceChoiceId));
        var key = (text, source?.Code, target.Code);

        lock (_cacheLock)
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                return [TranslatorResults.ToResult(cached)];
            }
        }

        var (translation, problem) = await TranslateAsync(apiKey, text, source, target, cancellationToken);
        if (translation is null)
        {
            return [TranslatorResults.ToResult(Hint(problem, TranslatorActions.WebsiteFor(text, target, source)))];
        }

        lock (_cacheLock)
        {
            if (_cache.Count > 100)
            {
                _cache.Clear();
            }

            _cache[key] = translation;
        }

        return [TranslatorResults.ToResult(translation)];
    }

    private static async Task<(Translation? Translation, TranslationProblem Problem)> TranslateAsync(
        string apiKey, string text, SourceLanguage? source, TargetLanguage target, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, DeepLApi.TranslateUrl(apiKey))
            {
                Content = new StringContent(DeepLApi.RequestBody(text, target, source), Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = AuthenticationHeaderValue.Parse(DeepLApi.Authorization(apiKey));
            using var response = await Http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return (null, DeepLApi.ProblemFor((int)response.StatusCode));
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            return DeepLApi.ParseResponse(json, text, target) is { } translation
                ? (translation, TranslationProblem.Unavailable)
                : (null, TranslationProblem.Unavailable);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // typed on: the launcher drops this answer
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or FormatException)
        {
            Debug.WriteLine($"DeepL: {ex.Message}");
            return (null, TranslationProblem.Unavailable);
        }
    }

    private static TranslationHint Hint(TranslationProblem problem, string? websiteUrl = null) =>
        new(problem, Strings.Get($"Hint_{problem}"), Strings.Get($"Hint_{problem}_Details"), websiteUrl);

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) => TranslatorActions.For(result);

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        try
        {
            return Task.FromResult((result.Data, action) switch
            {
                (Translation translation, _) when TranslatorActions.TextFor(translation, action) is { } copy => Copy(copy),
                (Translation translation, _) when action == TranslatorActions.OpenInDeepL => Open(translation.WebUrl),
                (TranslationHint { WebsiteUrl: { } url }, _) when action == TranslatorActions.OpenWebsite => Open(url),
                _ => ActionOutcome.Failed,
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine($"Action {action.Id} failed: {ex}");
            return Task.FromResult(ActionOutcome.Failed);
        }
    }

    private static ActionOutcome Copy(string text)
    {
        ClipboardText.Set(text);
        return ActionOutcome.Copied;
    }

    private static ActionOutcome Open(string url)
    {
        if (!url.StartsWith("https://www.deepl.com/", StringComparison.Ordinal))
        {
            return ActionOutcome.Failed;
        }

        Foreground.AllowAny();
        using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        return ActionOutcome.Launched;
    }

    // No icon of its own yet: the placeholder shows.
    /// <summary>DeepL's logo, for the scope's entry in the main search and for translations and hints.</summary>
    public async Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken)
    {
        if (iconKey != TranslatorResults.IconKey
            || typeof(TranslatorProvider).Assembly.GetManifestResourceStream("Ruedi.Translator.Assets.deepl.png") is not { } resource)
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

    /// <summary>A PNG scaled to <paramref name="size"/> pixels square (the logo is centered in a square).</summary>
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
            Debug.WriteLine($"DeepL logo not decodable: {ex.Message}");
            return null;
        }
    }

    // A short timeout: a slow answer is worse than a hint that offers DeepL's website.
    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Ruedi");
        return client;
    }
}
