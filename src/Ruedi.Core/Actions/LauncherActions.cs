using Ruedi.Core.Hotkeys;

namespace Ruedi.Core.Actions;

/// <summary>The launcher's own actions (favorites) and how they join a provider's actions.</summary>
public static class LauncherActions
{
    /// <summary>Opens and closes the action panel.</summary>
    public static readonly HotkeyGesture TogglePanel = new(HotkeyModifiers.Control, 'K');

    private static readonly HotkeyGesture FavoriteShortcut = new(HotkeyModifiers.Control, 'D'); // as in browsers

    public static readonly ResultAction AddToFavorites = new(
        "launcher.addToFavorites", "Action_AddToFavorites", "", ActionEffect.ChangesState, FavoriteShortcut); // FavoriteStar

    public static readonly ResultAction RemoveFromFavorites = new(
        "launcher.removeFromFavorites", "Action_RemoveFromFavorites", "", ActionEffect.ChangesState, FavoriteShortcut); // Unfavorite

    /// <summary>
    /// Hides the result from the launcher for good; it can be shown again on the "Hidden results" settings page, or
    /// right away with <see cref="UndoHide"/>. Ctrl+H: "hide".
    /// </summary>
    public static readonly ResultAction Hide = new(
        "launcher.hide", "Action_Hide", "", ActionEffect.ChangesState, new HotkeyGesture(HotkeyModifiers.Control, 'H')); // Hide

    /// <summary>Shows the result hidden last again, while the launcher still offers it (in its status line).</summary>
    public static readonly HotkeyGesture UndoHide = new(HotkeyModifiers.Control, 'Z');

    /// <summary>
    /// Opens a scope's search (<see cref="Search.SearchScope"/>): the one action of its entry in the main search.
    /// Enter, like opening anything else.
    /// </summary>
    public static readonly ResultAction EnterScope = new(
        "launcher.enterScope", "Action_EnterScope", "", ActionEffect.ChangesState, new HotkeyGesture(HotkeyModifiers.None, 0x0D)); // ChevronRight

    /// <summary>
    /// Opens the settings window on the result's source's page, e.g. from a hint that its API key is missing. A
    /// source offers it like its own actions; the launcher runs it. Enter.
    /// </summary>
    public static readonly ResultAction OpenSourceSettings = new(
        "launcher.openSourceSettings", "Action_OpenSourceSettings", "", ActionEffect.ChangesState, // Settings
        new HotkeyGesture(HotkeyModifiers.None, 0x0D));

    /// <summary>Opens the drop-down of the current scope's main option (<see cref="Search.SearchScope.MainChoice"/>).</summary>
    public static readonly HotkeyGesture OpenScopeChoice = new(HotkeyModifiers.Control, 'L');

    /// <summary>Opens the drop-down of the scope's other option (<see cref="Search.SearchScope.OtherChoice"/>): a source language.</summary>
    public static readonly HotkeyGesture OpenOtherScopeChoice = new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'L');

    public static bool IsFavoriteToggle(ResultAction action) =>
        action == AddToFavorites || action == RemoveFromFavorites;

    /// <summary>The launcher's own actions: they change launcher state and are never handed to a provider.</summary>
    public static bool IsLauncherAction(ResultAction action) =>
        IsFavoriteToggle(action) || action == Hide || action == EnterScope || action == OpenSourceSettings;

    /// <summary>
    /// All actions of a result in display order: the provider's actions in their order, with the favorite toggle
    /// after the actions that open something (and never before the primary action), and hiding last.
    /// </summary>
    public static IReadOnlyList<ResultAction> Compose(IReadOnlyList<ResultAction> providerActions, bool isFavorite)
    {
        var actions = providerActions.ToList();
        var index = actions.FindIndex(Math.Min(1, actions.Count), static a => a.Effect != ActionEffect.Opens);
        actions.Insert(index < 0 ? actions.Count : index, isFavorite ? RemoveFromFavorites : AddToFavorites);
        actions.Add(Hide);
        return actions;
    }

    /// <summary>The action among <paramref name="available"/> bound to <paramref name="pressed"/>, if any.</summary>
    public static ResultAction? MatchShortcut(IEnumerable<ResultAction> available, HotkeyGesture pressed) =>
        available.FirstOrDefault(a => a.Shortcut == pressed);
}
