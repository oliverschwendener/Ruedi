using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Core.Settings;

public sealed class LauncherSettings
{
    /// <summary>Global hotkey that brings up the launcher, e.g. "Alt+Space".</summary>
    public string Hotkey { get; set; } = HotkeyGesture.Default.ToString();

    /// <summary>
    /// The language of Ruedi's own texts: the Windows display language (the default, also for a settings file from
    /// before the setting existed) or one Ruedi ships. Applied when Ruedi starts (<see cref="AppLanguages.Tag"/>).
    /// </summary>
    public AppLanguage Language { get; set; } = AppLanguage.System;

    /// <summary>Color theme of Ruedi's windows.</summary>
    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>System backdrop material of Ruedi's windows.</summary>
    public WindowBackdrop Backdrop { get; set; } = WindowBackdrop.Acrylic;

    /// <summary>How large the rows (and icons) of the result list are.</summary>
    public ResultSize ResultSize { get; set; } = ResultSize.Small;

    /// <summary>
    /// What the launcher shows while nothing is typed: the result list (expanded, the default, also for a settings file
    /// from before the setting existed) or only the search bar (collapsed, see <see cref="LauncherCollapse"/>).
    /// </summary>
    public LauncherLayout Layout { get; set; } = LauncherLayout.Expanded;

    /// <summary>
    /// How the results below the favorites are arranged in the main search: a section per search source (the default,
    /// also for a settings file from before the setting existed) or one list ranked across all sources.
    /// </summary>
    public ResultGrouping Grouping { get; set; } = ResultGrouping.BySource;

    /// <summary>
    /// Whether the result list highlights the letters that matched the query. On by default, also for a settings file
    /// from before the setting existed. The keyword a result was found by shows either way.
    /// </summary>
    public bool HighlightMatches { get; set; } = true;

    /// <summary>How loosely titles match when nothing better does (<see cref="Search.SearchRanking.Fuzziness"/>).</summary>
    public FuzzyMatching FuzzyMatching { get; set; } = FuzzyMatching.Strict;

    /// <summary>Where the user dragged the launcher to (<see cref="LauncherPlacement"/>); null for the default spot.</summary>
    public LauncherPosition? LauncherPosition { get; set; }

    /// <summary>
    /// IDs of the results the user marked as favorites (<see cref="SearchResult.Id"/>, e.g. "apps:&lt;AUMID&gt;"),
    /// in the order they were added.
    /// </summary>
    public List<string> Favorites { get; set; } = [];

    /// <summary>
    /// IDs of the results the user hid (<see cref="SearchResult.Id"/>): never shown in the launcher again until shown
    /// again on the "Hidden results" settings page. In the order they were hidden.
    /// </summary>
    public List<string> Hidden { get; set; } = [];

    /// <summary>
    /// Each feature's own settings, by provider ID (<see cref="ISearchProvider.Id"/>). Only the feature knows what's
    /// inside; access goes through <see cref="FeatureSettings"/>.
    /// </summary>
    public Dictionary<string, JsonObject> Features { get; set; } = [];

    /// <summary>
    /// This instance made valid after deserialization: every list that JSON set to <c>null</c> ("favorites": null) is
    /// empty, and every enum given as a number that names no member ("theme": 7, which the string-enum converter
    /// accepts) is its default, so the rest of a hand-edited file still counts.
    /// </summary>
    internal LauncherSettings Normalized()
    {
        var defaults = new LauncherSettings();
        Favorites ??= [];
        Hidden ??= [];
        Features ??= [];
        Language = Enum.IsDefined(Language) ? Language : defaults.Language;
        Theme = Enum.IsDefined(Theme) ? Theme : defaults.Theme;
        Backdrop = Enum.IsDefined(Backdrop) ? Backdrop : defaults.Backdrop;
        ResultSize = Enum.IsDefined(ResultSize) ? ResultSize : defaults.ResultSize;
        Layout = Enum.IsDefined(Layout) ? Layout : defaults.Layout;
        Grouping = Enum.IsDefined(Grouping) ? Grouping : defaults.Grouping;
        FuzzyMatching = Enum.IsDefined(FuzzyMatching) ? FuzzyMatching : defaults.FuzzyMatching;
        return this;
    }

    /// <summary>The object holding <paramref name="featureId"/>'s settings, added if there is none yet.</summary>
    public JsonObject FeatureValues(string featureId)
    {
        if (!Features.TryGetValue(featureId, out var values) || values is null)
        {
            values = [];
            Features[featureId] = values;
        }

        return values;
    }

    public bool IsFavorite(string resultId) => Favorites.Contains(resultId, StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds or removes <paramref name="resultId"/>; returns whether it is a favorite afterwards.</summary>
    public bool ToggleFavorite(string resultId)
    {
        if (Favorites.RemoveAll(id => string.Equals(id, resultId, StringComparison.OrdinalIgnoreCase)) > 0)
        {
            return false;
        }

        Favorites.Add(resultId);
        return true;
    }

    public bool IsHidden(string resultId) => Hidden.Contains(resultId, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Hides <paramref name="resultId"/>. A hidden result is no favorite (it would never show anyway), so it stops
    /// being one. Returns whether it was a favorite, so undoing can restore that too.
    /// </summary>
    public bool Hide(string resultId)
    {
        var wasFavorite = Favorites.RemoveAll(id => string.Equals(id, resultId, StringComparison.OrdinalIgnoreCase)) > 0;
        if (!IsHidden(resultId))
        {
            Hidden.Add(resultId);
        }

        return wasFavorite;
    }

    /// <summary>Shows <paramref name="resultId"/> again; returns whether it was hidden.</summary>
    public bool Unhide(string resultId) =>
        Hidden.RemoveAll(id => string.Equals(id, resultId, StringComparison.OrdinalIgnoreCase)) > 0;

    public HotkeyGesture GetHotkey() =>
        HotkeyGesture.TryParse(Hotkey, out var gesture) && gesture.IsValidGlobalHotkey ? gesture : HotkeyGesture.Default;
}

/// <summary>The language of Ruedi's own texts (<see cref="LauncherSettings.Language"/>).</summary>
public enum AppLanguage
{
    /// <summary>The Windows display language, falling back to English when Ruedi doesn't ship it.</summary>
    System,
    English,
    German,
    SwissGerman,
}

/// <summary>The language tags behind <see cref="AppLanguage"/>, as Ruedi's string tables are named.</summary>
public static class AppLanguages
{
    /// <summary>
    /// The language tag Ruedi's texts are shown in for <paramref name="language"/>: "en-US", "de", "de-CH"; empty for
    /// <see cref="AppLanguage.System"/> (and anything unknown), which leaves the choice to Windows.
    /// </summary>
    public static string Tag(AppLanguage language) => language switch
    {
        AppLanguage.English => "en-US",
        AppLanguage.German => "de",
        AppLanguage.SwissGerman => "de-CH",
        AppLanguage.System => string.Empty,
        _ => string.Empty,
    };
}

public enum AppTheme
{
    System,
    Light,
    Dark,
}

public enum WindowBackdrop
{
    Mica,
    MicaAlt,
    Acrylic,
    None,
}

/// <summary>How large the rows of the result list are (<see cref="ResultMetrics"/>).</summary>
public enum ResultSize
{
    Small,
    Medium,
    Large,
}

/// <summary>What the launcher shows while nothing is typed (<see cref="LauncherSettings.Layout"/>).</summary>
public enum LauncherLayout
{
    /// <summary>The result list: favorites and everything else, as when searching.</summary>
    Expanded,

    /// <summary>Only the search bar; the window grows to show results once something is typed (or ↓ is pressed).</summary>
    Collapsed,
}

/// <summary>When the launcher shows only its search bar.</summary>
public static class LauncherCollapse
{
    /// <summary>
    /// Whether the launcher is collapsed to its search bar: only with the collapsed layout, in the main search with
    /// nothing typed, and until the user asks for the list (↓). A scope, its text editor and the action panel show
    /// content before anything is typed, so they're always expanded.
    /// </summary>
    public static bool IsCollapsed(LauncherLayout layout, string query, bool inScope, bool actionPanelOpen, bool expandedByUser) =>
        layout == LauncherLayout.Collapsed
        && string.IsNullOrWhiteSpace(query)
        && !inScope
        && !actionPanelOpen
        && !expandedByUser;
}

/// <summary>A row of the result list in logical pixels, for one <see cref="ResultSize"/>.</summary>
/// <param name="RowHeight">Height of a row.</param>
/// <param name="IconSize">Width and height of its icon.</param>
public readonly record struct ResultMetrics(int RowHeight, int IconSize)
{
    /// <summary>The largest <see cref="IconSize"/>: icons are loaded at this size, so they're sharp at every size.</summary>
    public const int LargestIconSize = 28;

    /// <summary>The metrics of <paramref name="size"/>; anything unknown is small, the default.</summary>
    public static ResultMetrics For(ResultSize size) => size switch
    {
        ResultSize.Medium => new(RowHeight: 48, IconSize: 24),
        ResultSize.Large => new(RowHeight: 56, IconSize: LargestIconSize),
        ResultSize.Small => new(RowHeight: 40, IconSize: 20),
        _ => new(RowHeight: 40, IconSize: 20),
    };

    /// <summary>The placeholder glyph shown until (or instead of) an icon; a little smaller than the icon.</summary>
    public int PlaceholderSize => IconSize * 4 / 5;
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(LauncherSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext
{
    /// <summary>
    /// The file is meant to be hand-editable, so keep "Alt+Space" readable instead of "Alt\u002BSpace".
    /// </summary>
    /// Created lazily: the generated <c>Default</c> is not initialized yet during static construction.
    public static SettingsJsonContext Readable => s_readable ??= new(new JsonSerializerOptions(Default.Options)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    });

    private static SettingsJsonContext? s_readable;
}

/// <summary>Loads and saves <see cref="LauncherSettings"/> as JSON; <see cref="Load"/> says what happens to a missing, invalid or unreadable file.</summary>
public sealed class SettingsStore(string filePath)
{
    public string FilePath { get; } = filePath;

    /// <summary>Where an unreadable settings file is kept before defaults replace it.</summary>
    public string BackupPath => FilePath + ".bak";

    /// <summary>The last <see cref="Load"/> couldn't read the file that exists: saving would lose it.</summary>
    private bool _unread;

    /// <summary>
    /// The saved settings. A missing file is created with defaults. A file that isn't valid settings (a typo in a
    /// hand-edited file) is kept as <see cref="BackupPath"/> before defaults replace it, so nothing is lost. A file
    /// that can't be read right now (locked, no access) is left alone: defaults are used for this run and
    /// <see cref="TrySave"/> refuses to write until a later load succeeds, so they never replace the unread file.
    /// </summary>
    public LauncherSettings Load()
    {
        _unread = false;
        if (!File.Exists(FilePath))
        {
            return SaveDefaults();
        }

        try
        {
            using var stream = File.OpenRead(FilePath);
            if (JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.LauncherSettings) is { } loaded)
            {
                return loaded.Normalized();
            }
        }
        catch (JsonException)
        {
            // Not valid settings: fall through to backing it up.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _unread = true;
            return new LauncherSettings();
        }

        if (TryBackUp())
        {
            return SaveDefaults();
        }

        _unread = true;
        return new LauncherSettings();
    }

    /// <summary>
    /// Writes <paramref name="settings"/> to a temporary file first and then replaces the settings file with it, so
    /// a crash while writing never leaves a half-written settings file. False when writing failed, or when the last
    /// <see cref="Load"/> couldn't read the file (saving would replace settings nobody has seen).
    /// </summary>
    public bool TrySave(LauncherSettings settings)
    {
        if (_unread)
        {
            return false;
        }

        var tempPath = FilePath + ".tmp";
        try
        {
            if (Path.GetDirectoryName(FilePath) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            using (var stream = File.Create(tempPath))
            {
                JsonSerializer.Serialize(stream, settings, SettingsJsonContext.Readable.LauncherSettings);
            }

            File.Move(tempPath, FilePath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TryDelete(tempPath);
            return false;
        }
    }

    /// <summary>
    /// Replaces the saved settings with defaults, keeping the current file as <see cref="BackupPath"/> first so a reset
    /// can be undone by hand. Also works when the last <see cref="Load"/> couldn't read the file. False, and nothing
    /// changed, when the backup or the save failed.
    /// </summary>
    public bool TryReset()
    {
        if (File.Exists(FilePath) && !TryBackUp())
        {
            return false;
        }

        _unread = false;
        return TrySave(new LauncherSettings());
    }

    private LauncherSettings SaveDefaults()
    {
        var settings = new LauncherSettings();
        TrySave(settings);
        return settings;
    }

    private bool TryBackUp()
    {
        try
        {
            File.Copy(FilePath, BackupPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: a leftover temp file is overwritten by the next save.
        }
    }
}
