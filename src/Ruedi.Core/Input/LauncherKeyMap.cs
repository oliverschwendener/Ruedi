using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;

namespace Ruedi.Core.Input;

public enum LauncherCommandKind
{
    /// <summary>Not a launcher key: let the text box handle it (typing, cursor keys, Ctrl+A, …).</summary>
    NotHandled,

    /// <summary>Handled, but nothing to do (e.g. Alt+Enter on a result without a Properties action).</summary>
    Swallow,

    /// <summary>Move the selection of the focused list by <see cref="LauncherCommand.Delta"/>.</summary>
    MoveSelection,

    OpenActionPanel,
    CloseActionPanel,

    /// <summary>Run <see cref="LauncherCommand.Action"/> on the selected result (or the one the panel acts on).</summary>
    RunAction,

    HideLauncher,
    OpenSettings,

    /// <summary>Show the result hidden last again (<see cref="LauncherActions.UndoHide"/>).</summary>
    UndoHide,

    /// <summary>Go back from a scope (<see cref="Search.SearchScope"/>) to the main search.</summary>
    LeaveScope,

    /// <summary>Open the drop-down of the scope's main option (<see cref="LauncherActions.OpenScopeChoice"/>).</summary>
    OpenScopeChoice,

    /// <summary>Open the drop-down of the scope's other option (<see cref="LauncherActions.OpenOtherScopeChoice"/>).</summary>
    OpenOtherScopeChoice,

    /// <summary>Show the result list while the launcher is collapsed to its search bar (<see cref="Settings.LauncherLayout.Collapsed"/>).</summary>
    Expand,
}

/// <summary>Where the search box is, as far as keys are concerned.</summary>
/// <param name="InScope">Inside a scope (files, …) rather than the main search: Esc goes back instead of closing.</param>
/// <param name="QueryIsEmpty">Nothing typed: Backspace in a scope goes back, as in other launchers.</param>
/// <param name="CanUndoHide">A result was just hidden and the launcher offers to undo that (Ctrl+Z).</param>
/// <param name="ScopeChoices">How many options the scope has to pick (a source and a target language): Ctrl+L opens the main one, Ctrl+Shift+L another.</param>
/// <param name="IsCollapsed">
/// Only the search bar shows (<see cref="Settings.LauncherCollapse"/>): ↓ shows the list, and keys that act on a result
/// do nothing, since no result is visible.
/// </param>
public readonly record struct SearchBoxState(
    bool InScope = false, bool QueryIsEmpty = false, bool CanUndoHide = false, int ScopeChoices = 0, bool IsCollapsed = false);

/// <summary>
/// What a key does in the launcher. Only <see cref="Move"/> carries a <see cref="Delta"/> and only <see cref="Run"/> an
/// <see cref="Action"/> (never null there); every other kind comes from <see cref="Of"/> and carries neither. The
/// window switches over <see cref="Kind"/>, an enum, so a new kind fails the build wherever it isn't handled.
/// </summary>
public readonly record struct LauncherCommand
{
    private LauncherCommand(LauncherCommandKind kind, int delta, ResultAction? action) =>
        (Kind, Delta, Action) = (kind, delta, action);

    public static readonly LauncherCommand NotHandled = Of(LauncherCommandKind.NotHandled);
    public static readonly LauncherCommand Swallow = Of(LauncherCommandKind.Swallow);

    public LauncherCommandKind Kind { get; }

    /// <summary>How far to move, for <see cref="LauncherCommandKind.MoveSelection"/>; 0 otherwise.</summary>
    public int Delta { get; }

    /// <summary>The action to run, for <see cref="LauncherCommandKind.RunAction"/>; null otherwise.</summary>
    public ResultAction? Action { get; }

    public bool IsHandled => Kind != LauncherCommandKind.NotHandled;

    /// <summary>A command without data; <see cref="Move"/> and <see cref="Run"/> make the two that have some.</summary>
    public static LauncherCommand Of(LauncherCommandKind kind) => kind is LauncherCommandKind.MoveSelection or LauncherCommandKind.RunAction
        ? throw new ArgumentException($"{kind} needs data: use {nameof(Move)} or {nameof(Run)}.", nameof(kind))
        : new(kind, 0, null);

    public static LauncherCommand Move(int delta) => new(LauncherCommandKind.MoveSelection, delta, null);

    public static LauncherCommand Run(ResultAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return new(LauncherCommandKind.RunAction, 0, action);
    }
}

/// <summary>
/// The launcher's keyboard behavior, independent of WinUI: which key does what in the search box and in the
/// action panel. The window only translates key events into <see cref="HotkeyGesture"/>s and carries out the
/// returned <see cref="LauncherCommand"/>.
/// </summary>
public static class LauncherKeyMap
{
    public const int PageStep = 8;

    private const uint VkBackspace = 0x08;
    private const uint VkTab = 0x09;
    private const uint VkEnter = 0x0D;
    private const uint VkEscape = 0x1B;
    private const uint VkPageUp = 0x21;
    private const uint VkPageDown = 0x22;
    private const uint VkUp = 0x26;
    private const uint VkDown = 0x28;
    private const uint VkApps = 0x5D;   // the context-menu ("Menu") key
    private const uint VkF10 = 0x79;
    private const uint VkComma = 0xBC;  // VK_OEM_COMMA

    /// <summary>Key pressed in the main search box.</summary>
    /// <param name="selectedActions">
    /// All actions of the selected result (primary first), or null when nothing is selected. Evaluated only for keys
    /// that need it, because computing actions can touch the file system.
    /// </param>
    /// <param name="state">
    /// Where the search box is: in a scope, Esc (and Backspace while empty) goes back; right after hiding a result,
    /// Ctrl+Z shows it again instead of undoing typing.
    /// </param>
    public static LauncherCommand ForSearchBox(
        HotkeyGesture pressed, Func<IReadOnlyList<ResultAction>?> selectedActions, SearchBoxState state = default)
    {
        if (state.IsCollapsed)
        {
            return ForCollapsed(pressed);
        }

        if (pressed == LauncherActions.TogglePanel || IsContextMenuKey(pressed))
        {
            return LauncherCommand.Of(LauncherCommandKind.OpenActionPanel);
        }

        if (state.CanUndoHide && pressed == LauncherActions.UndoHide)
        {
            return LauncherCommand.Of(LauncherCommandKind.UndoHide);
        }

        if (state.InScope && ForScopeChoice(pressed, state.ScopeChoices) is { } openChoice)
        {
            return openChoice;
        }

        if (state.InScope && (pressed == new HotkeyGesture(HotkeyModifiers.None, VkEscape)
            || (state.QueryIsEmpty && pressed == new HotkeyGesture(HotkeyModifiers.None, VkBackspace))))
        {
            return LauncherCommand.Of(LauncherCommandKind.LeaveScope);
        }

        // Modified shortcuts (Ctrl+Shift+Enter, Alt+Enter, Ctrl+Shift+C, Ctrl+D …) act on the selected result directly.
        if (pressed.Modifiers != HotkeyModifiers.None &&
            selectedActions() is { } actions &&
            LauncherActions.MatchShortcut(actions, pressed) is { } action)
        {
            return LauncherCommand.Run(action);
        }

        return pressed.VirtualKey switch
        {
            VkDown => LauncherCommand.Move(1),
            VkUp => LauncherCommand.Move(-1),
            VkPageDown => LauncherCommand.Move(PageStep),
            VkPageUp => LauncherCommand.Move(-PageStep),
            VkEnter when pressed.Modifiers == HotkeyModifiers.None =>
                selectedActions() is [var primary, ..] ? LauncherCommand.Run(primary) : LauncherCommand.Swallow,
            // A modified Enter without an action for this result (e.g. Alt+Enter on a Store app) must not open it.
            VkEnter => LauncherCommand.Swallow,
            VkEscape => LauncherCommand.Of(LauncherCommandKind.HideLauncher),
            VkComma when pressed.Modifiers.HasFlag(HotkeyModifiers.Control) => LauncherCommand.Of(LauncherCommandKind.OpenSettings),
            _ => LauncherCommand.NotHandled,
        };
    }

    /// <summary>
    /// Key pressed in the search box while only it shows: ↓ and Page Down show the list; Enter, ↑, Page Up and the
    /// action panel's keys do nothing (no result is visible to act on); Esc and Ctrl+, work as usual; the rest is typing.
    /// </summary>
    private static LauncherCommand ForCollapsed(HotkeyGesture pressed)
    {
        if (pressed == LauncherActions.TogglePanel || IsContextMenuKey(pressed))
        {
            return LauncherCommand.Swallow;
        }

        return pressed.VirtualKey switch
        {
            VkDown or VkPageDown when pressed.Modifiers == HotkeyModifiers.None => LauncherCommand.Of(LauncherCommandKind.Expand),
            VkDown or VkPageDown or VkUp or VkPageUp or VkEnter => LauncherCommand.Swallow,
            VkEscape => LauncherCommand.Of(LauncherCommandKind.HideLauncher),
            VkComma when pressed.Modifiers.HasFlag(HotkeyModifiers.Control) => LauncherCommand.Of(LauncherCommandKind.OpenSettings),
            _ => LauncherCommand.NotHandled,
        };
    }

    /// <summary>
    /// Key pressed in the text editor layout (<see cref="Search.ScopeLayout.TextEditor"/>), in its input or output box.
    /// Enter makes a new line and Tab moves between the boxes (the text box handles both); Ctrl+Enter runs the
    /// result's main action; Esc goes back; Ctrl+K, Ctrl+L and the result's own shortcuts work as in the list.
    /// </summary>
    /// <param name="resultActions">All actions of the shown result (main action first), or null when there is none.</param>
    /// <param name="scopeChoices">How many options the scope has (Ctrl+L, Ctrl+Shift+L).</param>
    public static LauncherCommand ForEditor(HotkeyGesture pressed, IReadOnlyList<ResultAction>? resultActions, int scopeChoices)
    {
        if (pressed == new HotkeyGesture(HotkeyModifiers.None, VkEscape))
        {
            return LauncherCommand.Of(LauncherCommandKind.LeaveScope);
        }

        if (pressed == LauncherActions.TogglePanel || IsContextMenuKey(pressed))
        {
            return resultActions is { Count: > 0 } ? LauncherCommand.Of(LauncherCommandKind.OpenActionPanel) : LauncherCommand.Swallow;
        }

        if (ForScopeChoice(pressed, scopeChoices) is { } openChoice)
        {
            return openChoice;
        }

        if (pressed == EditorRun)
        {
            return resultActions is [var primary, ..] ? LauncherCommand.Run(primary) : LauncherCommand.Swallow;
        }

        // The result's own shortcuts (Ctrl+Shift+C, …), but not the plain keys a text box needs (Enter, letters).
        if (pressed.Modifiers is not (HotkeyModifiers.None or HotkeyModifiers.Shift)
            && resultActions is not null
            && LauncherActions.MatchShortcut(resultActions, pressed) is { } action)
        {
            return LauncherCommand.Run(action);
        }

        return LauncherCommand.NotHandled;
    }

    /// <summary>Ctrl+L opens the main option, Ctrl+Shift+L the other one when there is one; null for other keys.</summary>
    private static LauncherCommand? ForScopeChoice(HotkeyGesture pressed, int scopeChoices) =>
        scopeChoices > 0 && pressed == LauncherActions.OpenScopeChoice ? LauncherCommand.Of(LauncherCommandKind.OpenScopeChoice)
        : scopeChoices > 1 && pressed == LauncherActions.OpenOtherScopeChoice ? LauncherCommand.Of(LauncherCommandKind.OpenOtherScopeChoice)
        : null;

    /// <summary>Ctrl+Enter: runs the main action in the text editor layout, where Enter makes a new line.</summary>
    public static readonly HotkeyGesture EditorRun = new(HotkeyModifiers.Control, VkEnter);

    /// <summary>Key pressed in the action panel's search box.</summary>
    /// <param name="targetActions">All actions of the result the panel acts on (for direct shortcuts).</param>
    /// <param name="selectedAction">The highlighted action in the panel, if any.</param>
    public static LauncherCommand ForActionPanel(HotkeyGesture pressed, IReadOnlyList<ResultAction>? targetActions, ResultAction? selectedAction)
    {
        if (pressed == LauncherActions.TogglePanel || IsContextMenuKey(pressed) || pressed.VirtualKey == VkEscape)
        {
            return LauncherCommand.Of(LauncherCommandKind.CloseActionPanel);
        }

        if (pressed.Modifiers != HotkeyModifiers.None &&
            targetActions is not null &&
            LauncherActions.MatchShortcut(targetActions, pressed) is { } action)
        {
            return LauncherCommand.Run(action);
        }

        return pressed.VirtualKey switch
        {
            VkDown => LauncherCommand.Move(1),
            VkUp => LauncherCommand.Move(-1),
            VkPageDown => LauncherCommand.Move(PageStep),
            VkPageUp => LauncherCommand.Move(-PageStep),
            VkEnter when pressed.Modifiers == HotkeyModifiers.None && selectedAction is { } selected => LauncherCommand.Run(selected),
            VkEnter => LauncherCommand.Swallow,
            // Keep keyboard focus inside the panel while it is open.
            VkTab => LauncherCommand.Swallow,
            _ => LauncherCommand.NotHandled,
        };
    }

    /// <summary>The Windows context-menu conventions: the Menu key and Shift+F10.</summary>
    private static bool IsContextMenuKey(HotkeyGesture pressed) =>
        pressed.VirtualKey == VkApps ||
        (pressed.VirtualKey == VkF10 && pressed.Modifiers == HotkeyModifiers.Shift);
}
