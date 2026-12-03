using Microsoft.UI.Xaml;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;

namespace Ruedi.Services;

/// <summary>
/// The single owner of <see cref="LauncherSettings"/> at runtime. Every change is saved immediately and
/// announced, so windows and the hotkey host update live — there is no Save button anywhere.
/// </summary>
internal sealed class SettingsService
{
    private readonly SettingsStore _store;
    private readonly LauncherSettings _settings;
    private readonly Dictionary<string, FeatureSettings> _features = new(StringComparer.Ordinal);

    // API keys and other secrets: Windows' credential store, never settings.json.
    private readonly ISecretStore _secrets = new Ruedi.Platform.CredentialSecretStore();

    public SettingsService(string filePath)
    {
        _store = new SettingsStore(filePath);
        _settings = _store.Load();
        SearchRanking.Fuzziness = _settings.FuzzyMatching;
    }

    /// <summary>How results match changed (fuzzy matching): searches must run again, not just redraw.</summary>
    public event EventHandler? MatchingChanged;

    public FuzzyMatching FuzzyMatching => _settings.FuzzyMatching;

    /// <summary>Sets how loosely titles match, everywhere at once; the open launcher searches again.</summary>
    public void SetFuzzyMatching(FuzzyMatching fuzziness)
    {
        if (_settings.FuzzyMatching == fuzziness)
        {
            return;
        }

        _settings.FuzzyMatching = fuzziness;
        SearchRanking.Fuzziness = fuzziness;
        _store.TrySave(_settings);
        MatchingChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Theme or backdrop changed.</summary>
    public event EventHandler? AppearanceChanged;

    public string FilePath => _store.FilePath;

    public HotkeyGesture Hotkey => _settings.GetHotkey();

    public AppTheme Theme => _settings.Theme;

    public WindowBackdrop Backdrop => _settings.Backdrop;

    public ElementTheme ElementTheme => Theme switch
    {
        AppTheme.Light => ElementTheme.Light,
        AppTheme.Dark => ElementTheme.Dark,
        AppTheme.System => ElementTheme.Default,
        _ => ElementTheme.Default,
    };

    /// <summary>
    /// The settings of the feature whose provider has the ID <paramref name="featureId"/>. Always the same instance
    /// for an ID, so everyone sees the same <see cref="FeatureSettings.Changed"/> events.
    /// </summary>
    public FeatureSettings Feature(string featureId)
    {
        if (!_features.TryGetValue(featureId, out var feature))
        {
            feature = new FeatureSettings(featureId, _settings.FeatureValues(featureId), () => _store.TrySave(_settings), _secrets);
            _features[featureId] = feature;
        }

        return feature;
    }

    /// <param name="resultId">A <see cref="Ruedi.Core.Search.SearchResult.Id"/>.</param>
    public bool IsFavorite(string resultId) => _settings.IsFavorite(resultId);

    /// <summary>Adds or removes a favorite and saves; returns whether the result is a favorite afterwards.</summary>
    public bool ToggleFavorite(string resultId)
    {
        var isFavorite = _settings.ToggleFavorite(resultId);
        _store.TrySave(_settings);
        return isFavorite;
    }

    /// <summary>A result was hidden or shown again (in the launcher or on the settings page).</summary>
    public event EventHandler? HiddenChanged;

    /// <summary>The hidden result IDs, in the order they were hidden.</summary>
    public IReadOnlyList<string> HiddenIds => [.. _settings.Hidden ?? []];

    /// <param name="resultId">A <see cref="Ruedi.Core.Search.SearchResult.Id"/>.</param>
    public bool IsHidden(string resultId) => _settings.IsHidden(resultId);

    /// <summary>Hides a result and saves; returns whether it was a favorite (it no longer is).</summary>
    public bool Hide(string resultId)
    {
        var wasFavorite = _settings.Hide(resultId);
        _store.TrySave(_settings);
        HiddenChanged?.Invoke(this, EventArgs.Empty);
        return wasFavorite;
    }

    /// <summary>Shows a hidden result again and saves; <paramref name="favorite"/> makes it a favorite again (undo).</summary>
    public void Unhide(string resultId, bool favorite = false)
    {
        if (!_settings.Unhide(resultId))
        {
            return;
        }

        if (favorite && !_settings.IsFavorite(resultId))
        {
            _settings.ToggleFavorite(resultId);
        }

        _store.TrySave(_settings);
        HiddenChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Persists the hotkey. Registering it is the caller's job (see <see cref="NativeHost"/>).</summary>
    public void SetHotkey(HotkeyGesture gesture)
    {
        _settings.Hotkey = gesture.ToString();
        _store.TrySave(_settings);
    }

    public void SetTheme(AppTheme theme)
    {
        if (_settings.Theme == theme)
        {
            return;
        }

        _settings.Theme = theme;
        _store.TrySave(_settings);
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Where the user dragged the launcher to; null until they do.</summary>
    public LauncherPosition? LauncherPosition => _settings.LauncherPosition;

    public void SetLauncherPosition(int x, int y)
    {
        if (_settings.LauncherPosition is { } current && current.X == x && current.Y == y)
        {
            return;
        }

        _settings.LauncherPosition = new LauncherPosition { X = x, Y = y };
        _store.TrySave(_settings);
    }

    /// <summary>Forgets where the launcher was dragged to: it opens in its usual spot again.</summary>
    public void ResetLauncherPosition()
    {
        if (_settings.LauncherPosition is null)
        {
            return;
        }

        _settings.LauncherPosition = null;
        _store.TrySave(_settings);
    }

    public ResultSize ResultSize => _settings.ResultSize;

    public void SetResultSize(ResultSize size)
    {
        if (_settings.ResultSize == size)
        {
            return;
        }

        _settings.ResultSize = size;
        _store.TrySave(_settings);
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    public LauncherLayout Layout => _settings.Layout;

    /// <summary>Collapses or expands the launcher while nothing is typed; the open launcher follows right away.</summary>
    public void SetLayout(LauncherLayout layout)
    {
        if (_settings.Layout == layout)
        {
            return;
        }

        _settings.Layout = layout;
        _store.TrySave(_settings);
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool HighlightMatches => _settings.HighlightMatches;

    /// <summary>Turns highlighting the matching letters on or off; the open launcher follows right away.</summary>
    public void SetHighlightMatches(bool highlight)
    {
        if (_settings.HighlightMatches == highlight)
        {
            return;
        }

        _settings.HighlightMatches = highlight;
        _store.TrySave(_settings);
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SetBackdrop(WindowBackdrop backdrop)
    {
        if (_settings.Backdrop == backdrop)
        {
            return;
        }

        _settings.Backdrop = backdrop;
        _store.TrySave(_settings);
        AppearanceChanged?.Invoke(this, EventArgs.Empty);
    }
}
