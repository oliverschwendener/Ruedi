using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Input;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;

namespace Ruedi.Tests;

/// <summary>
/// The "When the search is empty" setting (<see cref="LauncherLayout"/>): when the launcher collapses to its search
/// bar, how the setting is saved, and what keys do while collapsed.
/// </summary>
public sealed class LauncherLayoutTests : IDisposable
{
    private static readonly HotkeyGesture Down = new(HotkeyModifiers.None, 0x28);
    private static readonly HotkeyGesture Up = new(HotkeyModifiers.None, 0x26);
    private static readonly HotkeyGesture PageDown = new(HotkeyModifiers.None, 0x22);
    private static readonly HotkeyGesture Enter = new(HotkeyModifiers.None, 0x0D);
    private static readonly HotkeyGesture Esc = new(HotkeyModifiers.None, 0x1B);
    private static readonly HotkeyGesture CtrlComma = new(HotkeyModifiers.Control, 0xBC);
    private static readonly HotkeyGesture LetterA = new(HotkeyModifiers.None, 0x41);
    private static readonly SearchBoxState Collapsed = new(QueryIsEmpty: true, IsCollapsed: true);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    // ----- The setting -----

    [Fact]
    public void IsExpanded_ByDefault() => Assert.Equal(LauncherLayout.Expanded, new LauncherSettings().Layout);

    [Fact]
    public void IsExpanded_ForASettingsFileFromBeforeItExisted()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, """{ "hotkey": "Alt+Space", "resultSize": "Medium" }""");
        Assert.Equal(LauncherLayout.Expanded, new SettingsStore(path).Load().Layout);
    }

    [Fact]
    public void Collapsed_SurvivesSavingAndLoading()
    {
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"));
        Assert.True(store.TrySave(new LauncherSettings { Layout = LauncherLayout.Collapsed }));
        Assert.Equal(LauncherLayout.Collapsed, store.Load().Layout);
        Assert.Contains("\"layout\": \"Collapsed\"", File.ReadAllText(store.FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownNumber_IsExpanded()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, """{ "layout": 7 }""");
        Assert.Equal(LauncherLayout.Expanded, new SettingsStore(path).Load().Layout);
    }

    // ----- Group search results (ResultGrouping) -----

    [Fact]
    public void Grouping_IsBySource_ForASettingsFileFromBeforeItExisted()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, """{ "hotkey": "Alt+Space" }""");
        Assert.Equal(ResultGrouping.BySource, new SettingsStore(path).Load().Grouping);
    }

    [Fact]
    public void Grouping_Flat_SurvivesSavingAndLoading()
    {
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"));
        Assert.True(store.TrySave(new LauncherSettings { Grouping = ResultGrouping.Flat }));
        Assert.Equal(ResultGrouping.Flat, store.Load().Grouping);
        Assert.Contains("\"grouping\": \"Flat\"", File.ReadAllText(store.FilePath), StringComparison.Ordinal);
    }

    [Fact]
    public void Grouping_AnUnknownNumber_IsBySource()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, """{ "grouping": 7 }""");
        Assert.Equal(ResultGrouping.BySource, new SettingsStore(path).Load().Grouping);
    }

    // ----- When it collapses -----

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Collapses_WithTheCollapsedLayout_WhileNothingIsTyped(string query) =>
        Assert.True(LauncherCollapse.IsCollapsed(LauncherLayout.Collapsed, query, inScope: false, actionPanelOpen: false, expandedByUser: false));

    [Fact]
    public void NeverCollapses_WithTheExpandedLayout() =>
        Assert.False(LauncherCollapse.IsCollapsed(LauncherLayout.Expanded, "", inScope: false, actionPanelOpen: false, expandedByUser: false));

    [Fact]
    public void Expands_OnceSomethingIsTyped() =>
        Assert.False(LauncherCollapse.IsCollapsed(LauncherLayout.Collapsed, "word", inScope: false, actionPanelOpen: false, expandedByUser: false));

    [Fact]
    public void StaysExpanded_InAScope_ThatShowsContentBeforeTyping() =>
        Assert.False(LauncherCollapse.IsCollapsed(LauncherLayout.Collapsed, "", inScope: true, actionPanelOpen: false, expandedByUser: false));

    [Fact]
    public void StaysExpanded_WhileTheActionPanelIsOpen() =>
        Assert.False(LauncherCollapse.IsCollapsed(LauncherLayout.Collapsed, "", inScope: false, actionPanelOpen: true, expandedByUser: false));

    [Fact]
    public void Expands_WhenTheUserAsksForTheList() =>
        Assert.False(LauncherCollapse.IsCollapsed(LauncherLayout.Collapsed, "", inScope: false, actionPanelOpen: false, expandedByUser: true));

    // ----- Keys while collapsed -----

    [Fact]
    public void Down_AndPageDown_ShowTheList()
    {
        Assert.Equal(LauncherCommandKind.Expand, LauncherKeyMap.ForSearchBox(Down, NoActions, Collapsed).Kind);
        Assert.Equal(LauncherCommandKind.Expand, LauncherKeyMap.ForSearchBox(PageDown, NoActions, Collapsed).Kind);
    }

    [Fact]
    public void Down_MovesTheSelection_WhenExpanded() =>
        Assert.Equal(LauncherCommand.Move(1), LauncherKeyMap.ForSearchBox(Down, NoActions, Collapsed with { IsCollapsed = false }));

    [Fact]
    public void KeysThatActOnAResult_DoNothing_SinceNoneIsVisible()
    {
        // The first result is selected even while hidden: Enter, Ctrl+K and its shortcuts must not run it.
        IReadOnlyList<ResultAction> actions =
            [new ResultAction("open", "Action_Open", "", ActionEffect.Opens), LauncherActions.AddToFavorites];
        Assert.Equal(LauncherCommand.Swallow, LauncherKeyMap.ForSearchBox(Enter, () => actions, Collapsed));
        Assert.Equal(LauncherCommand.Swallow, LauncherKeyMap.ForSearchBox(Up, () => actions, Collapsed));
        Assert.Equal(LauncherCommand.Swallow, LauncherKeyMap.ForSearchBox(LauncherActions.TogglePanel, () => actions, Collapsed));
        Assert.NotEqual(
            LauncherCommandKind.RunAction,
            LauncherKeyMap.ForSearchBox(LauncherActions.AddToFavorites.Shortcut!.Value, () => actions, Collapsed).Kind);
    }

    [Fact]
    public void Esc_AndCtrlComma_WorkAsUsual()
    {
        Assert.Equal(LauncherCommandKind.HideLauncher, LauncherKeyMap.ForSearchBox(Esc, NoActions, Collapsed).Kind);
        Assert.Equal(LauncherCommandKind.OpenSettings, LauncherKeyMap.ForSearchBox(CtrlComma, NoActions, Collapsed).Kind);
    }

    [Fact]
    public void Typing_GoesToTheSearchBox() =>
        Assert.Equal(LauncherCommand.NotHandled, LauncherKeyMap.ForSearchBox(LetterA, NoActions, Collapsed));

    private static IReadOnlyList<ResultAction>? NoActions() => null;
}
