using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Input;

namespace Ruedi.Tests;

public class LauncherKeyMapTests
{
    private const uint Enter = 0x0D, Escape = 0x1B, Tab = 0x09, Up = 0x26, Down = 0x28, PageUp = 0x21, PageDown = 0x22;
    private const uint Apps = 0x5D, F10 = 0x79, Comma = 0xBC;
    private const HotkeyModifiers None = HotkeyModifiers.None, Ctrl = HotkeyModifiers.Control,
        Shift = HotkeyModifiers.Shift, Alt = HotkeyModifiers.Alt;

    /// <summary>
    /// Actions of a made-up source, shaped like real ones: opening actions with and without modifiers, copy actions
    /// with and without a shortcut. The keyboard routing must work for any source.
    /// </summary>
    private static class Fake
    {
        public static readonly ResultAction Open = new("open", "T_Open", "", ActionEffect.Opens, new(None, Enter));
        public static readonly ResultAction RunElevated = new("runElevated", "T_RunElevated", "", ActionEffect.Opens, new(Ctrl | Shift, Enter));
        public static readonly ResultAction Reveal = new("reveal", "T_Reveal", "", ActionEffect.Opens, new(Ctrl | Shift, 'E'));
        public static readonly ResultAction Properties = new("properties", "T_Properties", "", ActionEffect.Opens, new(Alt, Enter));
        public static readonly ResultAction CopyName = new("copyName", "T_CopyName", "", ActionEffect.Copies);
        public static readonly ResultAction CopyPath = new("copyPath", "T_CopyPath", "", ActionEffect.Copies, new(Ctrl | Shift, 'C'));
        public static readonly ResultAction CopyId = new("copyId", "T_CopyId", "", ActionEffect.Copies);
    }

    // A result with every kind of action, and one with only some (no Alt+Enter action, like a Store app).
    private static readonly IReadOnlyList<ResultAction> FullResult = LauncherActions.Compose(
        [Fake.Open, Fake.RunElevated, Fake.Reveal, Fake.Properties, Fake.CopyName, Fake.CopyPath, Fake.CopyId], isFavorite: false);

    private static readonly IReadOnlyList<ResultAction> LimitedResult =
        LauncherActions.Compose([Fake.Open, Fake.CopyName, Fake.CopyId], isFavorite: false);

    private static readonly IReadOnlyList<ResultAction> FavoriteResult = LauncherActions.Compose(
        [Fake.Open, Fake.RunElevated, Fake.Reveal, Fake.Properties, Fake.CopyName, Fake.CopyPath, Fake.CopyId], isFavorite: true);

    private static HotkeyGesture Key(HotkeyModifiers modifiers, uint vk) => new(modifiers, vk);

    private static LauncherCommand Search(HotkeyModifiers modifiers, uint vk, IReadOnlyList<ResultAction>? selected) =>
        LauncherKeyMap.ForSearchBox(Key(modifiers, vk), () => selected);

    private static LauncherCommand Panel(HotkeyModifiers modifiers, uint vk) => Panel(modifiers, vk, Fake.Open);

    private static LauncherCommand Panel(HotkeyModifiers modifiers, uint vk, ResultAction? highlighted) =>
        LauncherKeyMap.ForActionPanel(Key(modifiers, vk), FullResult, highlighted);

    // ----- Search box -----

    [Fact]
    public void SearchBox_PlainEnter_OpensSelectedApp()
    {
        Assert.Equal(LauncherCommand.Run(Fake.Open), Search(None, Enter, FullResult));
    }

    [Fact]
    public void SearchBox_Enter_WithNothingSelected_IsSwallowed()
    {
        Assert.Equal(LauncherCommand.Swallow, Search(None, Enter, selected: null));
    }

    [Fact]
    public void SearchBox_AltEnter_OnLimitedResult_DoesNotLaunchIt()
    {
        // Regression: Alt+Enter used to fall through to the plain-Enter case and launch the app.
        Assert.Equal(LauncherCommand.Swallow, Search(Alt, Enter, LimitedResult));
    }

    [Theory]
    [InlineData(Ctrl | Shift, Enter, "runElevated")]
    [InlineData(Ctrl | Shift, (uint)'E', "reveal")]
    [InlineData(Alt, Enter, "properties")]
    [InlineData(Ctrl | Shift, (uint)'C', "copyPath")]
    [InlineData(Ctrl, (uint)'D', "launcher.addToFavorites")]
    public void SearchBox_ActionShortcuts_RunOnSelectedApp(HotkeyModifiers modifiers, uint vk, string expectedId)
    {
        var command = Search(modifiers, vk, FullResult);
        Assert.Equal(LauncherCommandKind.RunAction, command.Kind);
        Assert.Equal(expectedId, command.Action!.Id);
    }

    [Fact]
    public void SearchBox_CtrlD_OnFavorite_RemovesIt()
    {
        Assert.Equal(LauncherCommand.Run(LauncherActions.RemoveFromFavorites), Search(Ctrl, 'D', FavoriteResult));
    }

    [Fact]
    public void SearchBox_ActionShortcut_WithNothingSelected_IsNotHandled()
    {
        // Lets the text box handle it (e.g. Ctrl+Shift+C) instead of acting on nothing.
        Assert.Equal(LauncherCommand.NotHandled, Search(Ctrl | Shift, 'C', selected: null));
    }

    [Theory]
    [InlineData(None, Down, 1)]
    [InlineData(None, Up, -1)]
    [InlineData(None, PageDown, LauncherKeyMap.PageStep)]
    [InlineData(None, PageUp, -LauncherKeyMap.PageStep)]
    public void SearchBox_NavigationKeys_MoveSelection(HotkeyModifiers modifiers, uint vk, int delta)
    {
        Assert.Equal(LauncherCommand.Move(delta), Search(modifiers, vk, FullResult));
    }

    [Theory]
    [InlineData(Ctrl, (uint)'K')]
    [InlineData(None, Apps)]
    [InlineData(Shift, F10)]
    public void SearchBox_PanelKeys_OpenActionPanel(HotkeyModifiers modifiers, uint vk)
    {
        Assert.Equal(LauncherCommandKind.OpenActionPanel, Search(modifiers, vk, FullResult).Kind);
    }

    [Fact]
    public void SearchBox_Escape_HidesLauncher()
    {
        Assert.Equal(LauncherCommandKind.HideLauncher, Search(None, Escape, FullResult).Kind);
    }

    [Fact]
    public void SearchBox_CtrlComma_OpensSettings()
    {
        Assert.Equal(LauncherCommandKind.OpenSettings, Search(Ctrl, Comma, FullResult).Kind);
        Assert.Equal(LauncherCommand.NotHandled, Search(None, Comma, FullResult));
    }

    [Theory]
    [InlineData(None, (uint)'A')]
    [InlineData(Shift, (uint)'A')]
    [InlineData(Ctrl, (uint)'A')]
    [InlineData(None, 0x08u)] // Backspace
    [InlineData(None, 0x25u)] // Left
    public void SearchBox_TypingAndEditingKeys_AreLeftToTheTextBox(HotkeyModifiers modifiers, uint vk)
    {
        Assert.Equal(LauncherCommand.NotHandled, Search(modifiers, vk, FullResult));
    }

    [Fact]
    public void SearchBox_PlainTyping_DoesNotComputeActions()
    {
        // Computing actions touches the file system; plain typing must not trigger it.
        var evaluated = false;
        LauncherKeyMap.ForSearchBox(Key(None, 'A'), () =>
        {
            evaluated = true;
            return FullResult;
        });
        Assert.False(evaluated);
    }

    // ----- Action panel -----

    [Fact]
    public void Panel_Enter_RunsHighlightedAction()
    {
        Assert.Equal(LauncherCommand.Run(Fake.CopyName), Panel(None, Enter, Fake.CopyName));
    }

    [Fact]
    public void Panel_Enter_WithNoMatchingActions_IsSwallowed()
    {
        Assert.Equal(LauncherCommand.Swallow, Panel(None, Enter, highlighted: null));
    }

    [Fact]
    public void Panel_ModifiedEnterWithoutAction_DoesNotRunHighlightedAction()
    {
        var storePanel = LauncherKeyMap.ForActionPanel(Key(Alt, Enter), LimitedResult, Fake.Open);
        Assert.Equal(LauncherCommand.Swallow, storePanel);
    }

    [Theory]
    [InlineData(None, Escape)]
    [InlineData(Ctrl, (uint)'K')]
    [InlineData(None, Apps)]
    [InlineData(Shift, F10)]
    public void Panel_CloseKeys_CloseThePanel(HotkeyModifiers modifiers, uint vk)
    {
        Assert.Equal(LauncherCommandKind.CloseActionPanel, Panel(modifiers, vk).Kind);
    }

    [Fact]
    public void Panel_DirectShortcut_RunsActionRegardlessOfHighlight()
    {
        Assert.Equal(LauncherCommand.Run(Fake.CopyPath), Panel(Ctrl | Shift, 'C', Fake.Open));
    }

    [Theory]
    [InlineData(None, Down, 1)]
    [InlineData(None, Up, -1)]
    [InlineData(None, PageDown, LauncherKeyMap.PageStep)]
    public void Panel_NavigationKeys_MoveActionSelection(HotkeyModifiers modifiers, uint vk, int delta)
    {
        Assert.Equal(LauncherCommand.Move(delta), Panel(modifiers, vk));
    }

    [Fact]
    public void Panel_Tab_KeepsFocusInPanel()
    {
        Assert.Equal(LauncherCommand.Swallow, Panel(None, Tab));
    }

    [Fact]
    public void Panel_Typing_FiltersActions()
    {
        Assert.Equal(LauncherCommand.NotHandled, Panel(None, 'P'));
    }

    // ----- Action policy -----

    [Fact]
    public void Policy_OnlyActionsThatOpenSomething_HideTheLauncher()
    {
        // Every action the panel can show for an app, including the favorite toggle in both states and hiding.
        var all = FullResult.Concat(FavoriteResult).Distinct().ToList();
        Assert.Equal(10, all.Count);

        string[] hiding = ["open", "runElevated", "reveal", "properties"];
        foreach (var action in all)
        {
            Assert.Equal(hiding.Contains(action.Id), ActionPolicy.HidesLauncherFirst(action));
        }
    }

    [Fact]
    public void Policy_OnlyTheLauncherFavoriteActions_AreToggles()
    {
        Assert.True(ActionPolicy.IsFavoriteToggle(LauncherActions.AddToFavorites));
        Assert.True(ActionPolicy.IsFavoriteToggle(LauncherActions.RemoveFromFavorites));
        Assert.Equal([LauncherActions.AddToFavorites], FullResult.Where(ActionPolicy.IsFavoriteToggle));
    }

    [Fact]
    public void Policy_Feedback_PerOutcome()
    {
        Assert.Equal(new ActionFeedback(false, "Status_Copied"), ActionPolicy.FeedbackFor(ActionOutcome.Copied));
        Assert.Equal(new ActionFeedback(true, "Status_ActionFailed", IsFailure: true), ActionPolicy.FeedbackFor(ActionOutcome.Failed));
        Assert.Equal(new ActionFeedback(false, null), ActionPolicy.FeedbackFor(ActionOutcome.Launched));
        Assert.Equal(new ActionFeedback(false, null), ActionPolicy.FeedbackFor(ActionOutcome.Cancelled));
    }

    [Fact]
    public void Policy_FavoriteStatus()
    {
        Assert.Equal("Status_FavoriteAdded", ActionPolicy.FavoriteStatusKey(true));
        Assert.Equal("Status_FavoriteRemoved", ActionPolicy.FavoriteStatusKey(false));
    }

    [Theory]
    [InlineData(LauncherCommandKind.MoveSelection)]
    [InlineData(LauncherCommandKind.RunAction)]
    public void Of_CommandsThatNeedData_AreRejected(LauncherCommandKind kind) =>
        Assert.Throws<ArgumentException>(() => LauncherCommand.Of(kind));

    [Fact]
    public void Of_CommandsWithoutData_CarryNone()
    {
        var command = LauncherCommand.Of(LauncherCommandKind.HideLauncher);
        Assert.Equal((LauncherCommandKind.HideLauncher, 0, null), (command.Kind, command.Delta, command.Action));
    }

    [Fact]
    public void Run_AlwaysCarriesItsAction()
    {
        var command = LauncherCommand.Run(LauncherActions.AddToFavorites);
        Assert.Equal(LauncherCommandKind.RunAction, command.Kind);
        Assert.Same(LauncherActions.AddToFavorites, command.Action);
        Assert.Throws<ArgumentNullException>(() => LauncherCommand.Run(null!));
    }

    [Fact]
    public void Default_IsNotHandled() => Assert.Equal(LauncherCommand.NotHandled, default);
}
