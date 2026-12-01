using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Imaging;
using Ruedi.Core.Input;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;

namespace Ruedi.Tests;

/// <summary>Hiding results: what is stored, what the launcher filters, the keys, and how the settings page names them.</summary>
public sealed class HidingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    // ----- Settings -----

    [Fact]
    public void Hide_StoresTheId_IgnoringCase_Once()
    {
        var settings = new LauncherSettings();
        settings.Hide("apps:Notepad");
        settings.Hide("APPS:notepad");
        Assert.Equal(["apps:Notepad"], settings.Hidden);
        Assert.True(settings.IsHidden("apps:NOTEPAD"));
    }

    [Fact]
    public void Hide_RemovesTheFavorite_AndSaysItWasOne()
    {
        var settings = new LauncherSettings { Favorites = ["apps:notepad", "apps:paint"] };
        Assert.True(settings.Hide("apps:notepad"));
        Assert.Equal(["apps:paint"], settings.Favorites);
        Assert.False(settings.Hide("apps:calc"));
    }

    [Fact]
    public void Unhide_ShowsItAgain_AndSaysWhetherItWasHidden()
    {
        var settings = new LauncherSettings { Hidden = ["apps:notepad"] };
        Assert.True(settings.Unhide("APPS:Notepad"));
        Assert.False(settings.IsHidden("apps:notepad"));
        Assert.False(settings.Unhide("apps:notepad"));
    }

    [Theory]
    [InlineData("""{ "hotkey": "Alt+Space" }""")] // from before hiding existed
    [InlineData("""{ "hidden": null }""")]
    public void SettingsWithoutAHiddenList_HideNothing_AndCanHide(string json)
    {
        var path = WriteSettings(json);
        var settings = new SettingsStore(path).Load();
        Assert.False(settings.IsHidden("apps:notepad"));
        settings.Hide("apps:notepad");
        Assert.True(settings.IsHidden("apps:notepad"));
    }

    [Fact]
    public void HiddenIds_SurviveSavingAndLoading()
    {
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"));
        var settings = new LauncherSettings();
        settings.Hide("bookmarks:https://example.com/");
        Assert.True(store.TrySave(settings));
        Assert.Equal(["bookmarks:https://example.com/"], store.Load().Hidden);
    }

    private string WriteSettings(string json)
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, json);
        return path;
    }

    // ----- Launcher -----

    private sealed class Source(string id, params SearchResult[] results) : ISearchProvider
    {
        public string Id => id;

        public string DisplayName => id;

        public string Description => id;

        public string Glyph => "";

        public event EventHandler? ResultsChanged { add { } remove { } }

        public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SearchResult>>(results);

        public IReadOnlyList<ResultAction> GetActions(SearchResult result) => [];

        public string GetActionTitle(ResultAction action) => action.TitleKey;

        public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action) => throw new NotSupportedException();

        public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Fact]
    public void HiddenResults_NeverShow_FromAnySource_NotEvenAsFavorites()
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "apps:notepad", "bookmarks:mail" };
        var apps = new Source("apps", new SearchResult("apps", "notepad", "Notepad"), new SearchResult("apps", "paint", "Paint"));
        var bookmarks = new Source("bookmarks", new SearchResult("bookmarks", "mail", "Mail"));
        using var aggregator = new SearchAggregator([apps, bookmarks], isFavorite: static _ => true, isHidden: hidden.Contains);

        aggregator.Search("");

        Assert.Equal(["Paint"], aggregator.Current.Results.Select(static r => r.Title));
    }

    [Fact]
    public void OneOffResults_CantBeHidden()
    {
        // A calculation's answer exists for one query only; even if its ID were stored, it still shows.
        var answer = new SearchResult("calculator", "answer", "84") { CanBeFavorite = false };
        using var aggregator = new SearchAggregator([new Source("calculator", answer)], static _ => false, isHidden: static _ => true);

        aggregator.Search("12*7");

        Assert.Equal(["84"], aggregator.Current.Results.Select(static r => r.Title));
    }

    [Fact]
    public void ShowingAgain_TakesEffectOnRecompose()
    {
        var hidden = new HashSet<string> { "apps:notepad" };
        using var aggregator = new SearchAggregator(
            [new Source("apps", new SearchResult("apps", "notepad", "Notepad"))], static _ => false, isHidden: hidden.Contains);
        aggregator.Search("");
        Assert.Empty(aggregator.Current.Results);

        hidden.Clear();
        aggregator.Recompose();

        Assert.Equal(["Notepad"], aggregator.Current.Results.Select(static r => r.Title));
    }

    [Fact]
    public void Hiding_IsTheLastAction_OnCtrlH_AndKeepsTheLauncherOpen()
    {
        var actions = LauncherActions.Compose([], isFavorite: false);
        Assert.Equal(LauncherActions.Hide, actions[^1]);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.Control, 'H'), LauncherActions.Hide.Shortcut);
        Assert.False(ActionPolicy.HidesLauncherFirst(LauncherActions.Hide));
        Assert.False(ActionPolicy.NeedsConfirmation(LauncherActions.Hide));
        Assert.True(LauncherActions.IsLauncherAction(LauncherActions.Hide));
    }

    [Fact]
    public void CtrlH_InTheSearchBox_HidesTheSelectedResult()
    {
        var actions = LauncherActions.Compose([], isFavorite: false);
        Assert.Equal(
            LauncherCommand.Run(LauncherActions.Hide),
            LauncherKeyMap.ForSearchBox(new HotkeyGesture(HotkeyModifiers.Control, 'H'), () => actions));
    }

    [Fact]
    public void CtrlZ_UndoesHiding_OnlyWhileOffered_OtherwiseTheTextBoxUndoesTyping()
    {
        var ctrlZ = new HotkeyGesture(HotkeyModifiers.Control, 'Z');
        Assert.Equal(
            LauncherCommandKind.UndoHide,
            LauncherKeyMap.ForSearchBox(ctrlZ, static () => null, new SearchBoxState(CanUndoHide: true)).Kind);
        Assert.Equal(LauncherCommand.NotHandled, LauncherKeyMap.ForSearchBox(ctrlZ, static () => null));
    }

    // ----- Settings page -----

    [Fact]
    public void Split_TakesTheProviderBeforeTheFirstColon()
    {
        Assert.Equal(("bookmarks", "https://example.com/"), HiddenResults.Split("bookmarks:https://example.com/"));
        Assert.Equal(("", "no-colon"), HiddenResults.Split("no-colon"));
    }

    [Fact]
    public void Resolve_NamesResultsFromTheirSourcesLists_Alphabetically()
    {
        IReadOnlyList<SearchResult>? ListOf(string providerId) => providerId switch
        {
            "apps" => [new("apps", "code", "Visual Studio Code"), new("apps", "calc", "Calculator")],
            "bookmarks" => [new("bookmarks", "https://mail.example/", "Mail")],
            _ => null,
        };

        var resolved = HiddenResults.Resolve(["apps:code", "bookmarks:https://mail.example/", "apps:calc"], ListOf);

        Assert.Equal(["Calculator", "Mail", "Visual Studio Code"], resolved.Select(static r => r.Title));
        Assert.All(resolved, static r => Assert.True(r.IsFound));
        Assert.Equal("bookmarks", resolved[1].ProviderId);
    }

    [Fact]
    public void Resolve_FallsBackToTheIdsOwnPart_ForResultsNoSourceHasAnymore()
    {
        var resolved = HiddenResults.Resolve(
            ["apps:gone.app!App", "system:ShutDown"],
            static providerId => providerId == "apps" ? [] : null); // "system" is off or unknown

        Assert.Equal(
            [new HiddenResult("apps:gone.app!App", "apps", "gone.app!App", false), new HiddenResult("system:ShutDown", "system", "ShutDown", false)],
            resolved);
    }

    [Fact]
    public void ProviderIds_AreTheSourcesToAsk() =>
        Assert.Equal(
            new HashSet<string> { "apps", "bookmarks" },
            HiddenResults.ProviderIds(["apps:a", "bookmarks:b", "apps:c"]));
}
