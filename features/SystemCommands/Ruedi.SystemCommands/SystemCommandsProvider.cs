using System.ComponentModel;
using System.Diagnostics;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Platform;
using Ruedi.SystemCommands.Core;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Ruedi.SystemCommands;

/// <summary>
/// What Windows does for the user, as commands: lock, sleep, sign out, restart, shut down, switch between dark and
/// light mode, empty the Recycle Bin. Found by name or by other words for them ("power off", "dark theme"); the ones
/// that close apps or delete files ask first (<see cref="SystemCommandResults.AsksFirst"/>).
/// </summary>
public sealed class SystemCommandsProvider : ISearchProvider, IDisposable
{
    // Icons: Power Options (Control Panel), the Settings app, the Recycle Bin.
    private const string PowerOptions = @"::{26EE0668-A00A-44D7-9371-BEB064C98683}\0\::{025A5937-A6BE-4686-A844-36FE4BEC8B6D}";
    private const string SettingsApp = @"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";
    private const string RecycleBin = "::{645FF040-5081-101B-9F08-00AA002F954E}";

    private readonly StaWorker _sta = new("Ruedi.SystemCommands");
    private IReadOnlyList<LocalizedCommand>? _commands;

    public string Id => SystemCommandResults.ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // PowerButton

    /// <summary>Raised after a theme switch: the other theme command takes its place.</summary>
    public event EventHandler? ResultsChanged;

    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken)
    {
        _commands ??= SystemCommandResults.All.Select(static c => new LocalizedCommand(
            c, Strings.Get(SystemCommandResults.TitleKey(c)), TitleKeywordSearch.ParseKeywords(Strings.Get(SystemCommandResults.KeywordsKey(c)))))
            .ToList();

        // Read each time: the user may have switched the theme in Settings meanwhile. One registry value: cheap.
        return Task.FromResult<IReadOnlyList<SearchResult>>(SystemCommandResults.Search(_commands, query, SystemTheme.Current()));
    }

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        SystemCommandResults.CommandOf(result) is { } command ? [SystemCommandResults.RunAction(command.Command)] : [];

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public ActionConfirmation GetConfirmation(ResultAction action) =>
        action.ConfirmationKey is { } key
            ? new(Strings.Get(key), Strings.Get(SystemCommandResults.ConfirmationDetailsKey(key)))
            : new(GetActionTitle(action));

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (SystemCommandResults.CommandOf(result) is not { } command
            || action != SystemCommandResults.RunAction(command.Command))
        {
            return Task.FromResult(ActionOutcome.Failed);
        }

        try
        {
            return Run(command.Command);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException or IOException)
        {
            Debug.WriteLine($"System command {command.Command} failed: {ex}");
            return Task.FromResult(ActionOutcome.Failed);
        }
    }

    private Task<ActionOutcome> Run(SystemCommand command)
    {
        switch (command)
        {
            case SystemCommand.Lock:
                return Done(PInvoke.LockWorkStation());
            case SystemCommand.Sleep:
                // Returns only after waking up: not on the UI thread.
                _ = Task.Run(static () => PInvoke.SetSuspendState(false, false, false));
                return Done(true);
            case SystemCommand.SignOut:
                return Done(StartShutdownExe("/l"));
            case SystemCommand.Restart:
                return Done(StartShutdownExe("/r /t 0"));
            case SystemCommand.ShutDown:
                // /hybrid: like Start → Shut down, which keeps fast startup working.
                return Done(StartShutdownExe("/s /hybrid /t 0"));
            case SystemCommand.DarkMode or SystemCommand.LightMode:
                SystemTheme.Set(command == SystemCommand.DarkMode ? AppTheme.Dark : AppTheme.Light);
                ResultsChanged?.Invoke(this, EventArgs.Empty);
                return Done(true);
            case SystemCommand.EmptyRecycleBin:
                // Already confirmed in the launcher; Windows shows its progress for a large bin. An empty bin is
                // "done" too (the call reports it as an error).
                return _sta.InvokeAsync(static () =>
                {
                    PInvoke.SHEmptyRecycleBin(HWND.Null, null, PInvoke.SHERB_NOCONFIRMATION);
                    return ActionOutcome.Launched;
                });
            default:
                return Done(false);
        }
    }

    private static Task<ActionOutcome> Done(bool succeeded) =>
        Task.FromResult(succeeded ? ActionOutcome.Launched : ActionOutcome.Failed);

    /// <summary>Windows' own shutdown.exe: it holds the privilege to restart and shut down, and lets apps object.</summary>
    private static bool StartShutdownExe(string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        return process is not null;
    }

    public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken)
    {
        var source = iconKey switch
        {
            SystemCommandResults.PowerIconKey => PowerOptions,
            SystemCommandResults.ThemeIconKey => SettingsApp,
            SystemCommandResults.RecycleBinIconKey => RecycleBin,
            _ => null,
        };
        return source is null ? Task.FromResult<IconPixels?>(null) : _sta.InvokeAsync(() => ShellIcons.Get(source, size));
    }

    public void Dispose() => _sta.Dispose();
}
