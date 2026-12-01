using Windows.ApplicationModel;

namespace Ruedi.Services;

internal enum StartupStatus
{
    /// <summary>No package identity (e.g. run unpackaged) or the task is missing.</summary>
    Unavailable,
    Enabled,
    Disabled,
    /// <summary>Turned off in Windows Settings / Task Manager; only the user can re-enable it there.</summary>
    DisabledByUser,
    DisabledByPolicy,
    EnabledByPolicy,
}

/// <summary>"Start with Windows" via the MSIX StartupTask declared in Package.appxmanifest.</summary>
internal static class StartupService
{
    private const string TaskId = "RuediStartup";

    public static async Task<StartupStatus> GetStatusAsync()
    {
        var task = await TryGetTaskAsync();
        return task is null ? StartupStatus.Unavailable : Map(task.State);
    }

    public static async Task<StartupStatus> SetEnabledAsync(bool enabled)
    {
        var task = await TryGetTaskAsync();
        if (task is null)
        {
            return StartupStatus.Unavailable;
        }

        try
        {
            if (enabled)
            {
                return Map(await task.RequestEnableAsync());
            }

            task.Disable();
            return Map(task.State);
        }
#pragma warning disable CA1031 // Called from an async void toggle handler; WinRT errors vary.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Called from the toggle's async void change handler: an escaping exception would end the process.
            System.Diagnostics.Debug.WriteLine($"StartupTask change failed: {ex.Message}");
            return await GetStatusAsync();
        }
    }

    private static async Task<StartupTask?> TryGetTaskAsync()
    {
        try
        {
            return await StartupTask.GetAsync(TaskId);
        }
#pragma warning disable CA1031 // Without package identity StartupTask throws various WinRT errors.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"StartupTask unavailable: {ex.Message}");
            return null;
        }
    }

    private static StartupStatus Map(StartupTaskState state) => state switch
    {
        StartupTaskState.Enabled => StartupStatus.Enabled,
        StartupTaskState.Disabled => StartupStatus.Disabled,
        StartupTaskState.DisabledByUser => StartupStatus.DisabledByUser,
        StartupTaskState.DisabledByPolicy => StartupStatus.DisabledByPolicy,
        StartupTaskState.EnabledByPolicy => StartupStatus.EnabledByPolicy,
        _ => StartupStatus.Unavailable,
    };
}
