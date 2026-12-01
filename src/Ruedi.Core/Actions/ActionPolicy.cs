namespace Ruedi.Core.Actions;

/// <summary>Result of running an action.</summary>
public enum ActionOutcome
{
    /// <summary>Something opened (app, Explorer, dialog).</summary>
    Launched,

    /// <summary>Text is on the clipboard.</summary>
    Copied,

    /// <summary>The user cancelled (e.g. declined the UAC prompt).</summary>
    Cancelled,

    Failed,
}

/// <summary>What the launcher shows after an action: whether to bring itself back, and which status message.</summary>
/// <param name="ShowLauncher">Bring the (hidden) launcher back, e.g. to report an error.</param>
/// <param name="StatusKey">Resource key of the footer message, or null for none.</param>
/// <param name="IsFailure">The message reports a failure: shown as an error, not as a confirmation.</param>
public readonly record struct ActionFeedback(bool ShowLauncher, string? StatusKey, bool IsFailure = false);

/// <summary>How the launcher behaves around actions, independent of how they are executed.</summary>
public static class ActionPolicy
{
    /// <summary>Favorites are launcher state: toggled in place, never handed to a provider.</summary>
    public static bool IsFavoriteToggle(ResultAction action) => LauncherActions.IsFavoriteToggle(action);

    /// <summary>
    /// Actions that open a window hide the launcher first, so the new window can take the foreground.
    /// Copying and favorites keep the launcher open to confirm in place.
    /// </summary>
    public static bool HidesLauncherFirst(ResultAction action) => action.Effect == ActionEffect.Opens;

    /// <summary>
    /// Actions with a <see cref="ResultAction.ConfirmationKey"/> ask first, however they are started (Enter, a
    /// shortcut, the action panel, a click). The launcher's own actions (favorites) have none.
    /// </summary>
    public static bool NeedsConfirmation(ResultAction action) => action.ConfirmationKey is not null;

    public static ActionFeedback FeedbackFor(ActionOutcome outcome) => outcome switch
    {
        ActionOutcome.Copied => new ActionFeedback(ShowLauncher: false, "Status_Copied"),
        ActionOutcome.Failed => new ActionFeedback(ShowLauncher: true, "Status_ActionFailed", IsFailure: true),
        ActionOutcome.Launched or ActionOutcome.Cancelled => new ActionFeedback(ShowLauncher: false, StatusKey: null),
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, null),
    };

    /// <summary>
    /// Runs a provider's action so that a bug in it becomes <see cref="ActionOutcome.Failed"/> feedback instead of an
    /// exception nobody observes. Cancellation is <see cref="ActionOutcome.Cancelled"/>.
    /// </summary>
    public static async Task<ActionOutcome> RunGuardedAsync(Func<Task<ActionOutcome>> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        try
        {
            return await run().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return ActionOutcome.Cancelled;
        }
#pragma warning disable CA1031 // Providers are independent features: a failing action must be reported, not crash.
        catch (Exception)
        {
            return ActionOutcome.Failed;
        }
#pragma warning restore CA1031
    }

    /// <summary>Footer message after hiding a result; formatted with the undo shortcut ("Ctrl+Z").</summary>
    public const string HiddenStatusKey = "Status_Hidden";

    public static string FavoriteStatusKey(bool isFavoriteNow) =>
        isFavoriteNow ? "Status_FavoriteAdded" : "Status_FavoriteRemoved";
}
