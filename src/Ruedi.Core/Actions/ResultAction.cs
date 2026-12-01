using Ruedi.Core.Hotkeys;

namespace Ruedi.Core.Actions;

/// <summary>What an action does, as far as the launcher is concerned (see <see cref="ActionPolicy"/>).</summary>
public enum ActionEffect
{
    /// <summary>Opens a window, an app, a dialog: the launcher hides first so it can take the foreground.</summary>
    Opens,

    /// <summary>Puts text on the clipboard: the launcher stays and confirms in place.</summary>
    Copies,

    /// <summary>Changes launcher state in place (favorites); only the launcher's own actions use it.</summary>
    ChangesState,
}

/// <summary>The localized texts of the dialog shown before an action runs (see <see cref="ResultAction.ConfirmationKey"/>).</summary>
/// <param name="Question">The dialog's title, e.g. "Quit Ruedi?".</param>
/// <param name="Details">The dialog's body: what happens if the user says yes. Null for none.</param>
public sealed record ActionConfirmation(string Question, string? Details = null);

/// <summary>One entry of the action panel (Ctrl+K), declared by a provider or by the launcher itself.</summary>
/// <param name="Id">Unique among the actions of one result; the provider recognizes its actions by it.</param>
/// <param name="TitleKey">Resource key of the localized title (see tools/Update-Strings.ps1).</param>
/// <param name="Glyph">Segoe Fluent Icons glyph.</param>
/// <param name="Shortcut">Runs the action directly from the search box (when it has modifiers) and the panel.</param>
/// <param name="ConfirmationKey">
/// Resource key of a question the launcher asks before running the action ("Quit Ruedi?"), resolved by the provider
/// (<see cref="Ruedi.Core.Search.ISearchProvider.GetConfirmation"/>). Null, the default: the action runs right away.
/// </param>
public sealed record ResultAction(
    string Id, string TitleKey, string Glyph, ActionEffect Effect, HotkeyGesture? Shortcut = null, string? ConfirmationKey = null);
