using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Core.Commands;

/// <summary>Something Ruedi itself can do, run from the result list like any other result.</summary>
public enum RuediCommand
{
    OpenSettings,
    ResetPosition,
    Quit,
}

/// <summary>A <see cref="RuediCommand"/> with its texts in the user's language.</summary>
/// <param name="Keywords">Other words the command is found by ("exit", "preferences"); matching ignores case.</param>
public sealed record LocalizedCommand(RuediCommand Command, string Title, IReadOnlyList<string> Keywords);

/// <summary>Ruedi's own commands (quit, settings, …) as search results.</summary>
public static class RuediCommands
{
    public const string ProviderId = "ruedi";

    /// <summary>Every command shows Ruedi's icon.</summary>
    public const string IconKey = "ruedi";

    /// <summary>Every command, in display order.</summary>
    public static readonly IReadOnlyList<RuediCommand> All = Enum.GetValues<RuediCommand>();

    private const uint Enter = 0x0D;

    /// <summary>
    /// The one action of a command: run it, titled like the command ("Quit Ruedi"). Quitting asks first: it is the
    /// one command that can't be undone from the launcher.
    /// </summary>
    public static ResultAction RunAction(RuediCommand command) => new(
        "run",
        TitleKey(command),
        "", // Play
        ActionEffect.Opens,
        new HotkeyGesture(HotkeyModifiers.None, Enter),
        ConfirmationKey: command == RuediCommand.Quit ? ConfirmationKey(command) : null);

    /// <summary>String key of a command's title.</summary>
    public static string TitleKey(RuediCommand command) => $"Command_{command}";

    /// <summary>String key of other words for a command, comma-separated.</summary>
    public static string KeywordsKey(RuediCommand command) => $"Command_{command}_Keywords";

    /// <summary>String key of the question asked before a command runs, for commands that ask (see <see cref="RunAction"/>).</summary>
    public static string ConfirmationKey(RuediCommand command) => $"Command_{command}_Confirmation";

    /// <summary>String key of the body under a confirmation question: what happens if the user says yes.</summary>
    public static string ConfirmationDetailsKey(string confirmationKey) => $"{confirmationKey}Details";

    /// <summary>The command name is the result ID, so a favorite survives a change of display language.</summary>
    public static SearchResult ToResult(LocalizedCommand command) =>
        new(ProviderId, command.Command.ToString(), command.Title)
        {
            IconKey = IconKey,
            Data = command,
            Keywords = command.Keywords,
        };

    public static LocalizedCommand? CommandOf(SearchResult result) => result.Data as LocalizedCommand;

    /// <summary>Commands matching <paramref name="query"/> (see <see cref="TitleKeywordSearch"/>); all of them for an empty one.</summary>
    public static List<SearchResult> Search(IEnumerable<LocalizedCommand> commands, string query) =>
        TitleKeywordSearch.Search(commands.Select(ToResult), query, static r => r.Title, static r => CommandOf(r)!.Keywords);
}
