using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Input;
using Ruedi.Core.Search;

namespace Ruedi.Tests;

/// <summary>The text editor layout (<see cref="ScopeLayout.TextEditor"/>): its keys, and what scopes and results say by default.</summary>
public class EditorLayoutTests
{
    private const uint Enter = 0x0D, Escape = 0x1B, Tab = 0x09, Up = 0x26, Backspace = 0x08, Apps = 0x5D;
    private const HotkeyModifiers None = HotkeyModifiers.None, Ctrl = HotkeyModifiers.Control, Shift = HotkeyModifiers.Shift;

    private static readonly ResultAction Copy = new("copy", "T_Copy", "", ActionEffect.Copies, new(None, Enter));
    private static readonly ResultAction CopyBoth = new("copyBoth", "T_CopyBoth", "", ActionEffect.Copies, new(Ctrl | Shift, 'C'));
    private static readonly ResultAction Open = new("open", "T_Open", "", ActionEffect.Opens, new(Ctrl | Shift, Enter));
    private static readonly IReadOnlyList<ResultAction> Actions = [Copy, CopyBoth, Open];

    private static LauncherCommand Editor(HotkeyModifiers modifiers, uint vk, IReadOnlyList<ResultAction>? actions = null, int choices = 2) =>
        LauncherKeyMap.ForEditor(new HotkeyGesture(modifiers, vk), actions ?? Actions, choices);

    [Theory]
    [InlineData(None, Enter)]       // a new line
    [InlineData(Shift, Enter)]
    [InlineData(None, Tab)]         // to the output box
    [InlineData(None, Up)]          // the cursor, not a selection
    [InlineData(None, Backspace)]   // deletes, even in an empty box: only Esc goes back
    [InlineData(None, 'A')]
    [InlineData(Shift, 'C')]        // a capital C, not Ctrl+Shift+C
    public void TextKeys_AreLeftToTheTextBox(HotkeyModifiers modifiers, uint vk) =>
        Assert.Equal(LauncherCommand.NotHandled, Editor(modifiers, vk));

    [Fact]
    public void PlainEnter_IsNotTheMainAction_EvenThoughTheActionSaysEnter() =>
        Assert.Equal(LauncherCommand.NotHandled, Editor(None, Enter));

    [Fact]
    public void CtrlEnter_RunsTheMainAction() =>
        Assert.Equal(LauncherCommand.Run(Copy), Editor(Ctrl, Enter));

    [Fact]
    public void CtrlEnter_WithoutAResult_IsSwallowed() =>
        Assert.Equal(LauncherCommand.Swallow, LauncherKeyMap.ForEditor(LauncherKeyMap.EditorRun, null, scopeChoices: 1));

    [Fact]
    public void ModifiedShortcuts_RunTheirAction()
    {
        Assert.Equal(LauncherCommand.Run(CopyBoth), Editor(Ctrl | Shift, 'C'));
        Assert.Equal(LauncherCommand.Run(Open), Editor(Ctrl | Shift, Enter));
    }

    [Fact]
    public void Escape_GoesBack() =>
        Assert.Equal(LauncherCommandKind.LeaveScope, Editor(None, Escape).Kind);

    [Fact]
    public void CtrlK_OpensTheActions_OnlyWhenThereAreAny()
    {
        Assert.Equal(LauncherCommandKind.OpenActionPanel, LauncherKeyMap.ForEditor(LauncherActions.TogglePanel, Actions, 1).Kind);
        Assert.Equal(LauncherCommandKind.OpenActionPanel, Editor(None, Apps).Kind);
        Assert.Equal(LauncherCommand.Swallow, LauncherKeyMap.ForEditor(LauncherActions.TogglePanel, null, 1));
        Assert.Equal(LauncherCommand.Swallow, LauncherKeyMap.ForEditor(LauncherActions.TogglePanel, [], 1));
    }

    [Fact]
    public void CtrlL_OpensTheChoice_OnlyWhenTheScopeHasOne()
    {
        Assert.Equal(LauncherCommandKind.OpenScopeChoice, LauncherKeyMap.ForEditor(LauncherActions.OpenScopeChoice, Actions, 1).Kind);
        Assert.Equal(LauncherCommand.NotHandled, LauncherKeyMap.ForEditor(LauncherActions.OpenScopeChoice, Actions, 0));
    }

    [Fact]
    public void CtrlShiftL_OpensTheOtherChoice_WhenThereAreTwo()
    {
        var ctrlShiftL = LauncherActions.OpenOtherScopeChoice;
        Assert.Equal(LauncherCommandKind.OpenOtherScopeChoice, LauncherKeyMap.ForEditor(ctrlShiftL, Actions, 2).Kind);
        Assert.Equal(LauncherCommand.NotHandled, LauncherKeyMap.ForEditor(ctrlShiftL, Actions, 1));
    }

    [Fact]
    public void Scopes_UseTheList_UnlessTheyAskForAnotherLayout()
    {
        var scope = new SearchScope("files", "Files", "Search files", "File name", []);
        Assert.Equal(ScopeLayout.List, scope.Layout);
        Assert.Equal(ScopeLayout.TextEditor, (scope with { Layout = ScopeLayout.TextEditor }).Layout);
    }

    [Fact]
    public void Results_AreAnswers_UnlessMarkedAsNotice()
    {
        var result = new SearchResult("x", "1", "Good morning");
        Assert.False(result.IsNotice);
        Assert.True((result with { IsNotice = true }).IsNotice);
    }
}
