using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.SystemCommands.Core;

/// <summary>Something Windows does for the user: power, session, appearance, cleanup.</summary>
public enum SystemCommand
{
    Lock,
    Sleep,
    SignOut,
    Restart,
    ShutDown,
    DarkMode,
    LightMode,
    EmptyRecycleBin,
}

/// <summary>Whether Windows and its apps currently use the dark or the light theme.</summary>
public enum AppTheme
{
    /// <summary>Couldn't be read: both theme commands are offered.</summary>
    Unknown,
    Light,
    Dark,
}

/// <summary>A <see cref="SystemCommand"/> with its texts in the user's language.</summary>
/// <param name="Keywords">Other words the command is found by ("power off", "dark theme"); matching ignores case.</param>
public sealed record LocalizedCommand(SystemCommand Command, string Title, IReadOnlyList<string> Keywords);

/// <summary>System commands as search results, and the one action each gets.</summary>
public static class SystemCommandResults
{
    public const string ProviderId = "system";

    /// <summary>Lock, sleep, sign out, restart and shut down share the power icon.</summary>
    public const string PowerIconKey = "power";

    public const string ThemeIconKey = "theme";

    public const string RecycleBinIconKey = "recyclebin";

    /// <summary>Every command, in display order.</summary>
    public static readonly IReadOnlyList<SystemCommand> All = Enum.GetValues<SystemCommand>();

    private const uint Enter = 0x0D;

    /// <summary>
    /// The commands that close the user's apps or delete files: they ask first. Locking, sleeping and switching the
    /// theme are harmless and run right away.
    /// </summary>
    public static bool AsksFirst(SystemCommand command) =>
        command is SystemCommand.SignOut or SystemCommand.Restart or SystemCommand.ShutDown or SystemCommand.EmptyRecycleBin;

    /// <summary>Only the theme switch that changes something is offered: "Switch to dark mode" while light, and back.</summary>
    public static bool IsAvailable(SystemCommand command, AppTheme theme) => command switch
    {
        SystemCommand.DarkMode => theme != AppTheme.Dark,
        SystemCommand.LightMode => theme != AppTheme.Light,
        SystemCommand.Lock or SystemCommand.Sleep or SystemCommand.SignOut or SystemCommand.Restart
            or SystemCommand.ShutDown or SystemCommand.EmptyRecycleBin => true,
        _ => true,
    };

    /// <summary>String key of a command's title (also its action's title: "Shut down").</summary>
    public static string TitleKey(SystemCommand command) => $"Command_{command}";

    /// <summary>String key of other words for a command, comma-separated.</summary>
    public static string KeywordsKey(SystemCommand command) => $"Command_{command}_Keywords";

    /// <summary>String key of the question asked before a command runs ("Shut down?"), for those that ask.</summary>
    public static string ConfirmationKey(SystemCommand command) => $"Command_{command}_Confirmation";

    /// <summary>String key of the body under a question: what happens if the user says yes.</summary>
    public static string ConfirmationDetailsKey(string confirmationKey) => $"{confirmationKey}Details";

    /// <summary>The one action of a command: run it (Enter), titled like the command; asks first if <see cref="AsksFirst"/>.</summary>
    public static ResultAction RunAction(SystemCommand command) => new(
        "run",
        TitleKey(command),
        "", // Play
        ActionEffect.Opens,
        new HotkeyGesture(HotkeyModifiers.None, Enter),
        ConfirmationKey: AsksFirst(command) ? ConfirmationKey(command) : null);

    public static string IconKeyOf(SystemCommand command) => command switch
    {
        SystemCommand.DarkMode or SystemCommand.LightMode => ThemeIconKey,
        SystemCommand.EmptyRecycleBin => RecycleBinIconKey,
        SystemCommand.Lock or SystemCommand.Sleep or SystemCommand.SignOut or SystemCommand.Restart
            or SystemCommand.ShutDown => PowerIconKey,
        _ => PowerIconKey,
    };

    /// <summary>The command name is the result ID, so a favorite survives a change of display language.</summary>
    public static SearchResult ToResult(LocalizedCommand command) =>
        new(ProviderId, command.Command.ToString(), command.Title)
        {
            IconKey = IconKeyOf(command.Command),
            Data = command,
            Keywords = command.Keywords,
        };

    public static LocalizedCommand? CommandOf(SearchResult result) => result.Data as LocalizedCommand;

    /// <summary>
    /// The available commands (<see cref="IsAvailable"/>) matching <paramref name="query"/> by title or keyword
    /// (see <see cref="TitleKeywordSearch"/>); all of them for an empty query.
    /// </summary>
    public static List<SearchResult> Search(IEnumerable<LocalizedCommand> commands, string query, AppTheme theme) =>
        TitleKeywordSearch.Search(
            commands.Where(c => IsAvailable(c.Command, theme)).Select(ToResult),
            query,
            static r => r.Title,
            static r => CommandOf(r)!.Keywords);
}
