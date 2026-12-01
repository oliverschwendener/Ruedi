using Microsoft.UI.Dispatching;
using Ruedi.Core.Actions;
using Ruedi.Core.Commands;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Platform;

namespace Ruedi.Services;

/// <summary>
/// Ruedi's own commands ("Quit Ruedi", "Open Ruedi settings", …) as search results, found by title or by other words
/// for them ("exit", "preferences"). Lives in the app rather than in a feature: running a command needs the app.
/// </summary>
internal sealed class RuediCommandsProvider : ISearchProvider, IDisposable
{
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly IReadOnlyDictionary<RuediCommand, Action> _handlers;
    private readonly StaWorker _sta = new("Ruedi.CommandIcons");
    private IReadOnlyList<LocalizedCommand>? _commands;

    /// <param name="handlers">What each command does; called on the UI thread once the launcher has hidden.</param>
    public RuediCommandsProvider(DispatcherQueue dispatcherQueue, IReadOnlyDictionary<RuediCommand, Action> handlers)
    {
        _dispatcherQueue = dispatcherQueue;
        _handlers = handlers;
    }

    public string Id => RuediCommands.ProviderId;

    public string DisplayName => Loc.Get("Commands_Source");

    public string Description => Loc.Get("Commands_Description");

    public string Glyph => ""; // LightningBolt

    // The list never changes while Ruedi runs.
    public event EventHandler? ResultsChanged { add { } remove { } }

    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken)
    {
        _commands ??= RuediCommands.All.Select(static c => new LocalizedCommand(
            c, Loc.Get(RuediCommands.TitleKey(c)), TitleKeywordSearch.ParseKeywords(Loc.Get(RuediCommands.KeywordsKey(c)))))
            .ToList();
        return Task.FromResult<IReadOnlyList<SearchResult>>(RuediCommands.Search(_commands, query));
    }

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        RuediCommands.CommandOf(result) is { } command ? [RuediCommands.RunAction(command.Command)] : [];

    public string GetActionTitle(ResultAction action) => Loc.Get(action.TitleKey);

    public ActionConfirmation GetConfirmation(ResultAction action) =>
        action.ConfirmationKey is { } key
            ? new(Loc.Get(key), Loc.Get(RuediCommands.ConfirmationDetailsKey(key)))
            : new(GetActionTitle(action));

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (RuediCommands.CommandOf(result) is not { } command
            || action != RuediCommands.RunAction(command.Command)
            || !_handlers.TryGetValue(command.Command, out var handler))
        {
            return Task.FromResult(ActionOutcome.Failed);
        }

        // Queued, not run here: the launcher finishes handling the action first (quitting disposes it).
        return Task.FromResult(_dispatcherQueue.TryEnqueue(() => handler()) ? ActionOutcome.Launched : ActionOutcome.Failed);
    }

    public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
        iconKey == RuediCommands.IconKey && Environment.ProcessPath is { } exe
            ? _sta.InvokeAsync(() => ShellIcons.Get(exe, size))
            : Task.FromResult<IconPixels?>(null);

    public void Dispose() => _sta.Dispose();
}
