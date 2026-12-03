using System.Text.Json.Nodes;
using Ruedi.Core.Settings;

namespace Ruedi.Tests;

public sealed class FeatureSettingsTests : IDisposable
{
    private static readonly ChecklistSetting Browsers = new(
        "excludedBrowsers", "Browsers", "", [new("edge", "Microsoft Edge"), new("chrome", "Google Chrome")]);

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));

    private int _saves;

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    private FeatureSettings Create(JsonObject? values = null) => new("bookmarks", values ?? [], () => _saves++);

    [Fact]
    public void Defaults_FeatureEnabled_EveryOptionChecked()
    {
        var settings = Create();

        Assert.True(settings.IsEnabled);
        Assert.True(settings.IsChecked(Browsers, "edge"));
        Assert.True(settings.IsChecked(Browsers, "chrome"));
        Assert.Equal(0, _saves);
    }

    [Fact]
    public void Changes_AreSavedAndAnnounced_OnlyWhenSomethingChanges()
    {
        var settings = Create();
        var changed = new List<string>();
        settings.Changed += (_, key) => changed.Add(key);

        settings.IsEnabled = false;
        settings.IsEnabled = false;
        settings.SetChecked(Browsers, "chrome", false);
        settings.SetChecked(Browsers, "chrome", false);
        settings.SetChecked(Browsers, "edge", true);

        Assert.False(settings.IsEnabled);
        Assert.False(settings.IsChecked(Browsers, "chrome"));
        Assert.True(settings.IsChecked(Browsers, "edge"));
        Assert.Equal([FeatureSettings.EnabledKey, "excludedBrowsers"], changed);
        Assert.Equal(2, _saves);
    }

    [Fact]
    public void Checklist_StoresTheUncheckedOptions_SoNewOptionsStartChecked()
    {
        var values = new JsonObject();
        var settings = Create(values);

        settings.SetChecked(Browsers, "chrome", false);

        Assert.Equal("""["chrome"]""", values["excludedBrowsers"]!.ToJsonString());
        Assert.True(settings.IsChecked(Browsers, "vivaldi"));

        settings.SetChecked(Browsers, "chrome", true);
        Assert.Equal("[]", values["excludedBrowsers"]!.ToJsonString());
    }

    [Fact]
    public void ValuesOfTheWrongType_ReadAsDefaults()
    {
        var values = JsonNode.Parse("""{ "enabled": "no", "excludedBrowsers": [1, "chrome", null] }""")!.AsObject();
        var settings = Create(values);

        Assert.True(settings.IsEnabled);
        Assert.Equal(["chrome"], settings.GetList("excludedBrowsers"));
    }

    [Fact]
    public void SaveThenLoad_KeepsEachFeaturesSettings()
    {
        var store = new SettingsStore(Path.Combine(_dir, "settings.json"));
        var launcher = new LauncherSettings();
        var bookmarks = new FeatureSettings("bookmarks", launcher.FeatureValues("bookmarks"), () => store.TrySave(launcher));
        var apps = new FeatureSettings("apps", launcher.FeatureValues("apps"), () => store.TrySave(launcher));

        bookmarks.SetChecked(Browsers, "edge", false);
        apps.IsEnabled = false;

        var loaded = store.Load();
        Assert.Equal(["edge"], new FeatureSettings("bookmarks", loaded.FeatureValues("bookmarks"), () => { }).GetList("excludedBrowsers"));
        Assert.False(new FeatureSettings("apps", loaded.FeatureValues("apps"), () => { }).IsEnabled);
        Assert.True(new FeatureSettings("files", loaded.FeatureValues("files"), () => { }).IsEnabled);
        Assert.Contains("\"features\": {", File.ReadAllText(store.FilePath), StringComparison.Ordinal);
    }

    private static readonly ChoiceSetting Icons = new(
        "icons", "Icons", "", [new("browser", "Browser"), new("website", "Website")], DefaultValue: "browser");

    [Fact]
    public void Choice_IsTheDefault_UntilTheUserPicksAnother()
    {
        var values = new JsonObject();
        var settings = Create(values);
        var changed = new List<string>();
        settings.Changed += (_, key) => changed.Add(key);

        Assert.Equal("browser", settings.GetChoice(Icons));

        settings.SetChoice(Icons, "browser"); // already the default: nothing to store
        Assert.False(values.ContainsKey("icons"));

        settings.SetChoice(Icons, "website");
        settings.SetChoice(Icons, "website");
        Assert.Equal("website", settings.GetChoice(Icons));
        Assert.Equal("website", values["icons"]!.GetValue<string>());

        settings.SetChoice(Icons, "browser"); // back to the default: removed, so a new default would apply
        Assert.False(values.ContainsKey("icons"));

        Assert.Equal(["icons", "icons"], changed);
        Assert.Equal(2, _saves);
    }

    [Theory]
    [InlineData("""{ "icons": "favicon" }""")] // an option that no longer exists
    [InlineData("""{ "icons": 3 }""")]
    [InlineData("""{ "icons": null }""")]
    public void Choice_UnknownStoredValue_ReadsAsTheDefault(string json) =>
        Assert.Equal("browser", Create(JsonNode.Parse(json)!.AsObject()).GetChoice(Icons));

    [Fact]
    public void Choice_ValueThatIsNoOption_Throws() =>
        Assert.Throws<ArgumentException>(() => Create().SetChoice(Icons, "favicon"));

    [Fact]
    public void OlderFileWithoutFeatures_HasEverythingEnabled()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, """{ "hotkey": "Ctrl+Alt+K", "features": null }""");

        var loaded = new SettingsStore(path).Load();

        Assert.True(new FeatureSettings("apps", loaded.FeatureValues("apps"), () => { }).IsEnabled);
    }

    [Fact]
    public void Toggle_ReadsItsDefault_AndStoresOnlyWhatDiffersFromIt()
    {
        var toggle = new ToggleSetting("queryEntry", "Suggest", "", DefaultValue: true);
        var values = new JsonObject();
        var settings = Create(values);
        var changed = new List<string>();
        settings.Changed += (_, key) => changed.Add(key);

        Assert.True(settings.IsOn(toggle));
        settings.SetOn(toggle, true);
        Assert.Equal(0, _saves);

        settings.SetOn(toggle, false);
        Assert.False(settings.IsOn(toggle));
        Assert.False(values["queryEntry"]!.GetValue<bool>());

        settings.SetOn(toggle, true);
        Assert.True(settings.IsOn(toggle));
        Assert.False(values.ContainsKey("queryEntry"));
        Assert.Equal(["queryEntry", "queryEntry"], changed);
        Assert.Equal(2, _saves);
    }

    private static readonly ChecklistSetting Engines = new(
        "disabledEngines", "Engines", "", [new("google", "Google"), new("duckduckgo", "DuckDuckGo"), new("brave", "Brave")],
        new ChecklistSubSwitch("suggestedEngines", "Suggest", ["google"]));

    [Fact]
    public void SubSwitch_IsOnForItsDefaultsOnly_UntilTheUserSwitchesAny()
    {
        var values = new JsonObject();
        var settings = Create(values);

        Assert.True(settings.IsSubSwitchOn(Engines, "google"));
        Assert.False(settings.IsSubSwitchOn(Engines, "duckduckgo"));
        Assert.False(settings.IsSubSwitchOn(Engines, "brave"));
        settings.SetSubSwitchOn(Engines, "google", true);
        Assert.Equal(0, _saves);
        Assert.False(values.ContainsKey("suggestedEngines"));
    }

    [Fact]
    public void SubSwitch_StoresWhatItsOnFor_EvenNone_AndIsApartFromTheOptions()
    {
        var values = new JsonObject();
        var settings = Create(values);
        var changed = new List<string>();
        settings.Changed += (_, key) => changed.Add(key);

        settings.SetSubSwitchOn(Engines, "duckduckgo", true);
        Assert.True(settings.IsSubSwitchOn(Engines, "duckduckgo"));
        Assert.True(settings.IsSubSwitchOn(Engines, "google"));

        // Turning the last one off is stored too: an empty list isn't the default.
        settings.SetSubSwitchOn(Engines, "google", false);
        settings.SetSubSwitchOn(Engines, "duckduckgo", false);
        Assert.False(settings.IsSubSwitchOn(Engines, "google"));
        Assert.Empty(values["suggestedEngines"]!.AsArray());

        // Unchecking an option leaves its sub switch alone.
        settings.SetSubSwitchOn(Engines, "brave", true);
        settings.SetChecked(Engines, "brave", false);
        Assert.True(settings.IsSubSwitchOn(Engines, "brave"));
        Assert.False(settings.IsChecked(Engines, "brave"));

        Assert.Equal(["suggestedEngines", "suggestedEngines", "suggestedEngines", "suggestedEngines", "disabledEngines"], changed);
    }

    [Fact]
    public void SubSwitch_OfAChecklistWithoutOne_Throws() =>
        Assert.Throws<ArgumentException>(() => Create().IsSubSwitchOn(Browsers, "edge"));
}
