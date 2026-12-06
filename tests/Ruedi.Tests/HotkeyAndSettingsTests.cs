using Ruedi.Core.Hotkeys;
using Ruedi.Core.Settings;

namespace Ruedi.Tests;

public class HotkeyGestureTests
{
    [Theory]
    [InlineData("Alt+Space", HotkeyModifiers.Alt, 0x20u)]
    [InlineData("ctrl + shift + k", HotkeyModifiers.Control | HotkeyModifiers.Shift, (uint)'K')]
    [InlineData("Win+Alt+F5", HotkeyModifiers.Win | HotkeyModifiers.Alt, 0x74u)]
    public void TryParse_ParsesValidGestures(string text, HotkeyModifiers modifiers, uint vk)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(modifiers, gesture.Modifiers);
        Assert.Equal(vk, gesture.VirtualKey);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Space")]
    [InlineData("Hyper+Space")]
    [InlineData("Alt+Banana")]
    public void TryParse_RejectsInvalidGestures(string text)
    {
        Assert.False(HotkeyGesture.TryParse(text, out _));
    }

    [Theory]
    [InlineData("Alt+Space", true)]
    [InlineData("Ctrl+Shift+K", true)]
    [InlineData("Win+Alt+F5", true)]
    [InlineData("Shift+K", false)]
    public void IsValidGlobalHotkey_RequiresNonShiftModifier(string text, bool expected)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(expected, gesture.IsValidGlobalHotkey);
    }

    [Fact]
    public void IsValidGlobalHotkey_RejectsModifierOnlyGesture()
    {
        Assert.False(new HotkeyGesture(HotkeyModifiers.Control, 0xA2 /* VK_LCONTROL */).IsValidGlobalHotkey);
    }

    [Fact]
    public void GetParts_ReturnsKeycapsInCanonicalOrder()
    {
        Assert.True(HotkeyGesture.TryParse("shift+alt+ctrl+k", out var gesture));
        Assert.Equal(["Ctrl", "Alt", "Shift", "K"], gesture.GetParts());
    }

    [Theory]
    [InlineData("Ctrl+Alt+=")]
    [InlineData("Ctrl+Alt+[")]
    [InlineData("Win+Shift+VK6B")]
    [InlineData("Ctrl+Alt+PrintScreen")]
    public void UnusualKeys_RoundTrip(string text)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(text, gesture.ToString());
    }

    [Fact]
    public void ModifiersOnly_ShowsJustModifiers()
    {
        var partial = new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0);
        Assert.Equal(["Ctrl", "Alt"], partial.GetParts());
        Assert.False(partial.IsValidGlobalHotkey);
    }

    [Fact]
    public void ToString_RoundTrips()
    {
        Assert.Equal("Alt+Space", HotkeyGesture.Default.ToString());
        Assert.True(HotkeyGesture.TryParse("Ctrl+Alt+F12", out var g));
        Assert.Equal("Ctrl+Alt+F12", g.ToString());
    }
}

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public void Load_CreatesDefaultsWhenMissing()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var settings = store.Load();
        Assert.Equal("Alt+Space", settings.Hotkey);
        Assert.True(File.Exists(store.FilePath));
    }

    [Fact]
    public void SaveThenLoad_RoundTrips()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        store.TrySave(new LauncherSettings { Hotkey = "Ctrl+Alt+K", Theme = AppTheme.Dark, Backdrop = WindowBackdrop.MicaAlt, ResultSize = ResultSize.Small });
        var loaded = store.Load();
        Assert.Equal("Ctrl+Alt+K", loaded.Hotkey);
        Assert.Equal(AppTheme.Dark, loaded.Theme);
        Assert.Equal(WindowBackdrop.MicaAlt, loaded.Backdrop);
        Assert.Equal(ResultSize.Small, loaded.ResultSize);
        var json = File.ReadAllText(store.FilePath);
        Assert.Contains("\"backdrop\": \"MicaAlt\"", json, StringComparison.Ordinal);
        Assert.Contains("\"hotkey\": \"Ctrl+Alt+K\"", json, StringComparison.Ordinal);
        Assert.Contains("\"theme\": \"Dark\"", File.ReadAllText(store.FilePath), StringComparison.Ordinal);
        Assert.Contains("\"resultSize\": \"Small\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Load_OlderFileWithoutTheme_DefaultsToSystem()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{ "hotkey": "Ctrl+Alt+K" }""");
        var settings = new SettingsStore(path).Load();
        Assert.Equal(AppTheme.System, settings.Theme);
        Assert.Equal(WindowBackdrop.Acrylic, settings.Backdrop);
        Assert.Equal(ResultSize.Small, settings.ResultSize);
        Assert.Equal("Ctrl+Alt+K", settings.Hotkey);
    }

    [Fact]
    public void Language_DefaultsToWindows_AndRoundTripsByName()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{ "hotkey": "Ctrl+Alt+K" }""");
        var store = new SettingsStore(path);
        Assert.Equal(AppLanguage.System, store.Load().Language);

        store.TrySave(new LauncherSettings { Language = AppLanguage.SwissGerman });

        Assert.Contains("\"language\": \"SwissGerman\"", File.ReadAllText(path), StringComparison.Ordinal);
        Assert.Equal(AppLanguage.SwissGerman, store.Load().Language);
    }

    [Theory]
    [InlineData(AppLanguage.System, "")]
    [InlineData(AppLanguage.English, "en-US")]
    [InlineData(AppLanguage.German, "de")]
    [InlineData(AppLanguage.SwissGerman, "de-CH")]
    [InlineData((AppLanguage)42, "")]
    public void LanguageTag_NamesTheStringTable_OrLeavesItToWindows(AppLanguage language, string tag) =>
        Assert.Equal(tag, AppLanguages.Tag(language));

    [Fact]
    public void EveryLanguageTag_HasAStringTable()
    {
        var strings = Path.Combine(RepositoryFiles.Root, "src", "Ruedi", "Strings");
        foreach (var language in Enum.GetValues<AppLanguage>().Where(static l => l != AppLanguage.System))
        {
            Assert.True(Directory.Exists(Path.Combine(strings, AppLanguages.Tag(language))), language.ToString());
        }
    }

    [Fact]
    public void ResultMetrics_GrowWithTheSize_SmallIsTheDefault()
    {
        var small = ResultMetrics.For(ResultSize.Small);
        var medium = ResultMetrics.For(ResultSize.Medium);
        var large = ResultMetrics.For(ResultSize.Large);

        Assert.True(small.RowHeight < medium.RowHeight && medium.RowHeight < large.RowHeight);
        Assert.True(small.IconSize < medium.IconSize && medium.IconSize < large.IconSize);
        Assert.Equal(new ResultMetrics(40, 20), small);
        Assert.Equal(new ResultMetrics(48, 24), medium);
        Assert.Equal(new ResultMetrics(56, 28), large);
        Assert.Equal(small, ResultMetrics.For((ResultSize)42));
        Assert.Equal(ResultMetrics.LargestIconSize, large.IconSize);
        Assert.All(new[] { small, medium, large }, m => Assert.True(m.PlaceholderSize > 0 && m.PlaceholderSize < m.IconSize));
    }

    [Fact]
    public void GetHotkey_InvalidStoredGesture_FallsBackToDefault()
    {
        Assert.Equal(HotkeyGesture.Default, new LauncherSettings { Hotkey = "Shift+K" }.GetHotkey());
    }

    [Fact]
    public void Load_CorruptFile_FallsBackToDefaults()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ not json");
        var settings = new SettingsStore(path).Load();
        Assert.Equal(HotkeyGesture.Default, settings.GetHotkey());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "theme": "Darkk", "favorites": ["apps:paint"] }""")] // a typo in a hand-edited file
    [InlineData("""{ "hotkey": 5 }""")]
    [InlineData("null")]
    public void Load_UnreadableFile_KeepsItAsBackup_InsteadOfLosingIt(string json)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, json);

        var store = new SettingsStore(path);
        var settings = store.Load();

        Assert.Equal(HotkeyGesture.Default, settings.GetHotkey());
        Assert.Equal(json, File.ReadAllText(store.BackupPath));
        Assert.Equal("Alt+Space", store.Load().Hotkey);
    }

    [Fact]
    public void Load_LockedFile_FallsBackToDefaults_WithoutOverwritingIt()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        const string Json = """{ "hotkey": "Ctrl+Alt+K" }""";
        File.WriteAllText(path, Json);

        var store = new SettingsStore(path);
        LauncherSettings settings;
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            settings = store.Load();
        }

        Assert.Equal("Alt+Space", settings.Hotkey);
        Assert.Equal(Json, File.ReadAllText(path));

        // Once the lock is gone, a change made during this run must not replace the unread file with defaults.
        settings.ToggleFavorite("apps:paint");
        Assert.False(store.TrySave(settings));
        Assert.Equal(Json, File.ReadAllText(path));

        // The next successful load makes saving possible again.
        var reloaded = store.Load();
        Assert.Equal("Ctrl+Alt+K", reloaded.Hotkey);
        Assert.True(store.TrySave(reloaded));
    }

    [Fact]
    public void Load_UndefinedEnumNumbers_FallBackToTheirDefaults_KeepingTheRest()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{ "language": 5, "theme": 7, "backdrop": 99, "resultSize": -1, "fuzzyMatching": 9, "hotkey": "Ctrl+Alt+K" }""");

        var settings = new SettingsStore(path).Load();

        var defaults = new LauncherSettings();
        Assert.Equal(
            (defaults.Language, defaults.Theme, defaults.Backdrop, defaults.ResultSize, defaults.FuzzyMatching, "Ctrl+Alt+K"),
            (settings.Language, settings.Theme, settings.Backdrop, settings.ResultSize, settings.FuzzyMatching, settings.Hotkey));
    }

    [Theory]
    [InlineData("""{ "favorites": null }""")]
    [InlineData("""{ "favorites": null, "hidden": null, "features": null }""")]
    public void Load_NullLists_AreEmpty_AndUsable(string json)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, json);

        var settings = new SettingsStore(path).Load();

        Assert.False(settings.IsFavorite("apps:paint"));
        Assert.True(settings.ToggleFavorite("apps:paint"));
        Assert.False(settings.Hide("apps:calc"));
        Assert.NotNull(settings.Favorites);
        Assert.NotNull(settings.Hidden);
        Assert.NotNull(settings.Features);
    }

    [Fact]
    public void TrySave_ReplacesTheFile_WithoutLeavingATempFileBehind()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        Assert.True(store.TrySave(new LauncherSettings { Hotkey = "Ctrl+Alt+K" }));
        Assert.True(store.TrySave(new LauncherSettings { Hotkey = "Ctrl+Alt+J" }));

        Assert.Equal("Ctrl+Alt+J", store.Load().Hotkey);
        Assert.Equal(["settings.json"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }
}
