using System.Text.Json.Nodes;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Input;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;

namespace Ruedi.Tests;

/// <summary>A scope's options (a source and a target language), secrets in settings, and opening a source's settings from a result.</summary>
public class ScopeChoiceAndSecretTests
{
    // ----- Scope option -----

    private static readonly ScopeChoice Languages =
        new("target", "Target language", [new SettingOption("DE", "Deutsch"), new SettingOption("EN-US", "English"), new SettingOption("FR", "Français")], "DE");

    private static readonly ScopeChoice Sources =
        new("source", "Source language", [new SettingOption("auto", "Detect language"), new SettingOption("DE", "Deutsch")], "auto");

    [Fact]
    public void Pick_SelectsAnOption_AndIgnoresAnythingElse()
    {
        Assert.Equal(("FR", 2), (Languages.Pick("FR").Value, Languages.Pick("FR").SelectedIndex));
        Assert.Same(Languages, Languages.Pick("XX"));
        Assert.Equal(0, Languages.SelectedIndex);
    }

    private static readonly HotkeyGesture CtrlL = new(HotkeyModifiers.Control, 'L');
    private static readonly HotkeyGesture CtrlShiftL = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'L');

    [Fact]
    public void CtrlL_OpensTheOption_OnlyInAScopeThatHasOne()
    {
        Assert.Equal(
            LauncherCommandKind.OpenScopeChoice,
            LauncherKeyMap.ForSearchBox(CtrlL, static () => null, new SearchBoxState(InScope: true, ScopeChoices: 1)).Kind);
        Assert.Equal(LauncherCommand.NotHandled, LauncherKeyMap.ForSearchBox(CtrlL, static () => null, new SearchBoxState(InScope: true)));
        Assert.Equal(LauncherCommand.NotHandled, LauncherKeyMap.ForSearchBox(CtrlL, static () => null));
    }

    [Fact]
    public void CtrlShiftL_OpensTheOtherOption_OnlyWhenThereAreTwo()
    {
        Assert.Equal(
            LauncherCommandKind.OpenOtherScopeChoice,
            LauncherKeyMap.ForSearchBox(CtrlShiftL, static () => null, new SearchBoxState(InScope: true, ScopeChoices: 2)).Kind);
        Assert.Equal(LauncherCommand.NotHandled, LauncherKeyMap.ForSearchBox(CtrlShiftL, static () => null, new SearchBoxState(InScope: true, ScopeChoices: 1)));
    }

    [Fact]
    public void TheMainOption_IsTheMarkedOne_ElseTheFirst()
    {
        var both = new SearchScope("deepl", "DeepL", "Translate", "Text", [], Choices: [Sources, Languages with { IsMain = true }]);
        Assert.Equal(("target", "source"), (both.MainChoice!.Id, both.OtherChoice!.Id));

        var unmarked = both with { Choices = [Sources, Languages] };
        Assert.Equal(("source", "target"), (unmarked.MainChoice!.Id, unmarked.OtherChoice!.Id));

        var one = both with { Choices = [Languages] };
        Assert.Equal("target", one.MainChoice!.Id);
        Assert.Null(one.OtherChoice);

        var none = new SearchScope("files", "Files", "Search files", "Name", []);
        Assert.Empty(none.AllChoices);
        Assert.Null(none.MainChoice);
    }

    [Fact]
    public void PickingInOneOption_LeavesTheOthers()
    {
        var scope = new SearchScope("deepl", "DeepL", "Translate", "Text", [], Choices: [Sources, Languages]);
        var picked = scope.Pick("source", "DE");
        Assert.Equal(("DE", "DE"), (picked.ValueOf("source"), picked.ValueOf("target")));
        Assert.Equal("FR", picked.Pick("target", "FR").ValueOf("target"));
        Assert.Equal("DE", picked.Pick("target", "FR").ValueOf("source"));
        Assert.Null(scope.ValueOf("nothing"));
    }

    [Fact]
    public void TheSourceIsAsked_WithTheOptionPicked()
    {
        var source = new RecordingSource();
        var scope = new SearchScope("deepl", "DeepL", "Translate", "Text", [], Choices: [Languages]);
        using var aggregator = new SearchAggregator([source], static _ => false);

        aggregator.SetScope("translator", scope);
        aggregator.Search("Guten Morgen");
        aggregator.SetScope("translator", scope.Pick("target", "FR"));
        aggregator.Search("Guten Morgen");

        Assert.Equal(["DE", "FR"], source.Picked);
    }

    private sealed class RecordingSource : ISearchProvider
    {
        public List<string?> Picked { get; } = [];

        public string Id => "translator";

        public string DisplayName => "Translator";

        public string Description => "Translator";

        public string Glyph => "";

        public IReadOnlyList<SearchScope> Scopes => [new("deepl", "DeepL", "Translate", "Text", [], Choices: [Languages])];

        public event EventHandler? ResultsChanged { add { } remove { } }

        public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SearchResult>>([]);

        public Task<IReadOnlyList<SearchResult>> QueryAsync(SearchScope scope, string query, CancellationToken cancellationToken)
        {
            Picked.Add(scope.ValueOf("target"));
            return Task.FromResult<IReadOnlyList<SearchResult>>([]);
        }

        public IReadOnlyList<ResultAction> GetActions(SearchResult result) => [];

        public string GetActionTitle(ResultAction action) => action.TitleKey;

        public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action) => throw new NotSupportedException();

        public Task<Ruedi.Core.Imaging.IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    // ----- Secrets -----

    private sealed class FakeStore : ISecretStore
    {
        public Dictionary<string, string> Secrets { get; } = [];

        public string? Read(string name) => Secrets.GetValueOrDefault(name);

        public void Write(string name, string? value)
        {
            if (value is null)
            {
                Secrets.Remove(name);
            }
            else
            {
                Secrets[name] = value;
            }
        }
    }

    private static readonly SecretSetting ApiKey = new("apiKey", "API key", "Your key");

    [Fact]
    public void Secrets_GoToTheStore_NeverIntoTheSettingsFile()
    {
        var store = new FakeStore();
        var values = new JsonObject();
        var saves = 0;
        var settings = new FeatureSettings("translator", values, () => saves++, store);
        var changed = new List<string>();
        settings.Changed += (_, key) => changed.Add(key);

        settings.SetSecret(ApiKey, "  abc:fx ");

        Assert.Equal("abc:fx", settings.GetSecret(ApiKey));
        Assert.Equal("abc:fx", store.Secrets["translator.apiKey"]); // named per feature
        Assert.Empty(values);                                       // nothing in settings.json
        Assert.Equal(0, saves);
        Assert.Equal(["apiKey"], changed);                          // the feature still hears about it
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void EmptyingTheField_RemovesTheSecret(string? value)
    {
        var store = new FakeStore();
        var settings = new FeatureSettings("translator", [], () => { }, store);
        settings.SetSecret(ApiKey, "abc");

        settings.SetSecret(ApiKey, value);

        Assert.Null(settings.GetSecret(ApiKey));
        Assert.Empty(store.Secrets);
    }

    [Fact]
    public void SettingTheSameSecretAgain_ChangesNothing()
    {
        var settings = new FeatureSettings("translator", [], () => { }, new FakeStore());
        settings.SetSecret(ApiKey, "abc");
        var changes = 0;
        settings.Changed += (_, _) => changes++;

        settings.SetSecret(ApiKey, "abc");

        Assert.Equal(0, changes);
    }

    // ----- Opening a source's settings from a result -----

    [Fact]
    public void OpenSourceSettings_IsTheLaunchersOwn_AndKeepsTheLauncherOpen()
    {
        Assert.True(LauncherActions.IsLauncherAction(LauncherActions.OpenSourceSettings));
        Assert.False(ActionPolicy.HidesLauncherFirst(LauncherActions.OpenSourceSettings));
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, 0x0D), LauncherActions.OpenSourceSettings.Shortcut);
    }
}
