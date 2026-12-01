using System.ComponentModel;
using System.Diagnostics;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Platform;
using Ruedi.WindowsSettings.Core;

namespace Ruedi.WindowsSettings;

/// <summary>
/// Pages of the Windows Settings app ("Bluetooth", "Display", "Wi-Fi", …), found by their title or by other words
/// for them ("dark mode", "uninstall"), and opened with their <c>ms-settings:</c> link. A fixed list
/// (<see cref="SettingsPage.All"/>) with texts in the user's language; built once.
/// </summary>
public sealed class WindowsSettingsProvider : ISearchProvider, IDisposable
{
    // The Settings app; its icon is every result's icon.
    private const string SettingsApp = @"shell:AppsFolder\windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel";

    private readonly StaWorker _sta = new("Ruedi.SettingsIcons");
    private IReadOnlyList<SearchResult>? _all;

    public string Id => SettingsResults.ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // System

    // The list never changes while Ruedi runs.
    public event EventHandler? ResultsChanged { add { } remove { } }

    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken)
    {
        _all ??= SettingsResults.FromPages(SettingsPage.All.Select(Localize));
        return Task.FromResult<IReadOnlyList<SearchResult>>(SettingsResults.Search(_all, query));
    }

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        SettingsResults.PageOf(result) is null ? [] : SettingsActions.All;

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (SettingsResults.PageOf(result) is not { } page)
        {
            return Task.FromResult(ActionOutcome.Failed);
        }

        try
        {
            return Task.FromResult(action switch
            {
                _ when action == SettingsActions.Open => Open(page.Page.Uri),
                _ when action == SettingsActions.CopyLink => Copy(page.Page.Uri),
                _ => ActionOutcome.Failed,
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine($"Action {action.Id} failed for {page.Page.Uri}: {ex}");
            return Task.FromResult(ActionOutcome.Failed);
        }
    }

    public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
        iconKey == SettingsResults.IconKey
            ? _sta.InvokeAsync(() => ShellIcons.Get(SettingsApp, size))
            : Task.FromResult<IconPixels?>(null);

    private static LocalizedPage Localize(SettingsPage page) =>
        new(page, Strings.Get(page.TitleKey), Strings.Get(page.CategoryKey), TitleKeywordSearch.ParseKeywords(Strings.Get(page.KeywordsKey)));

    private static ActionOutcome Open(string uri)
    {
        if (!SettingsActions.IsOpenable(uri))
        {
            return ActionOutcome.Failed;
        }

        Foreground.AllowAny();
        using var process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        return ActionOutcome.Launched;
    }

    private static ActionOutcome Copy(string text)
    {
        ClipboardText.Set(text);
        return ActionOutcome.Copied;
    }

    public void Dispose() => _sta.Dispose();
}
