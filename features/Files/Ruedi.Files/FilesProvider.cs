using System.ComponentModel;
using System.Data.OleDb;
using System.Diagnostics;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;
using Ruedi.Files.Core;
using Ruedi.Platform;

namespace Ruedi.Files;

/// <summary>
/// Files and folders from the Windows Search index (what File Explorer's search box finds), in a search of their own
/// (<see cref="SearchScope"/>): the main search lists "Search files and folders", which opens it, and (unless turned
/// off) "Search files and folders for “…”" for whatever is typed, which opens it with that text. Only indexed
/// locations are found (Settings → Privacy & security → Searching Windows decides which).
/// </summary>
public sealed class FilesProvider : ISearchProvider, IDisposable
{
    // The index through its OLE DB provider; part of Windows Search, which every Windows has.
    private const string ConnectionString = "Provider=Search.CollatorDSO;Extended Properties='Application=Windows';";

    // File Explorer: the icon of the scope's entry.
    private const string Explorer = @"shell:AppsFolder\Microsoft.Windows.Explorer";
    private const string ScopeIconKey = "<explorer>";

    private readonly StaWorker _sta = new("Ruedi.FileIcons");
    private readonly FeatureSettings _settings;
    private readonly ToggleSetting _queryEntry;

    /// <param name="settings">This feature's settings (<see cref="FileSearch.ProviderId"/>): whether every main search suggests a file search.</param>
    public FilesProvider(FeatureSettings settings)
    {
        _settings = settings;
        _queryEntry = new ToggleSetting(
            FileSearch.QueryEntryKey,
            Strings.Get("Setting_QueryEntry"),
            Strings.Get("Setting_QueryEntryDescription"),
            DefaultValue: true);
        _settings.Changed += (_, key) =>
        {
            if (key == _queryEntry.Key)
            {
                ResultsChanged?.Invoke(this, EventArgs.Empty); // the main search's entries follow
            }
        };
    }

    public string Id => FileSearch.ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // Folder

    public IReadOnlyList<SearchScope> Scopes =>
    [
        new SearchScope(
            "files",
            Strings.Get("Source"),
            Strings.Get("Scope_Title"),
            Strings.Get("Scope_Placeholder"),
            TitleKeywordSearch.ParseKeywords(Strings.Get("Scope_Keywords")),
            ScopeIconKey,
            QueryTitle: _settings.IsOn(_queryEntry) ? Strings.Get("Scope_QueryTitle") : null),
    ];

    public IReadOnlyList<FeatureSetting> Settings => [_queryEntry];

    // A query costs a round trip to the Windows Search service: wait for a pause in typing.
    public TimeSpan QueryDelay => TimeSpan.FromMilliseconds(150);

    // The index changes all the time; every search asks it anew. Raised only when the main search's entries change.
    public event EventHandler? ResultsChanged;

    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken)
    {
        if (FileSearch.Query(query) is not { } sql)
        {
            return Task.FromResult<IReadOnlyList<SearchResult>>([]);
        }

        return Task.Run<IReadOnlyList<SearchResult>>(() => Run(sql, cancellationToken), cancellationToken);
    }

    private static List<SearchResult> Run(string sql, CancellationToken cancellationToken)
    {
        using var connection = new OleDbConnection(ConnectionString);
        connection.Open();
#pragma warning disable CA2100 // Built by FileSearch.Query from words stripped of quotes and wildcards (FileSearch.Words, tested).
        using var command = new OleDbCommand(sql, connection);
#pragma warning restore CA2100
        using var cancel = cancellationToken.Register(command.Cancel);
        using var reader = command.ExecuteReader();

        var results = new List<SearchResult>();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string? Text(int column) => reader.IsDBNull(column) ? null : reader.GetValue(column) as string;
            uint? attributes = reader.IsDBNull(3) ? null : Convert.ToUInt32(reader.GetValue(3), System.Globalization.CultureInfo.InvariantCulture);
            if (FileSearch.ToItem(Text(0), Text(1), Text(2), attributes) is { } item)
            {
                results.Add(FileSearch.ToResult(item));
            }
        }

        return results;
    }

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        FileSearch.ItemOf(result) is null ? [] : FileActions.All;

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (FileSearch.ItemOf(result) is not { } item)
        {
            return Task.FromResult(ActionOutcome.Failed);
        }

        try
        {
            return Task.FromResult(action switch
            {
                _ when action == FileActions.Open => Open(item.Path),
                _ when action == FileActions.ShowInExplorer => ShowInExplorer(item.Path),
                _ when FileActions.TextFor(item, action) is { } text => Copy(text),
                _ => ActionOutcome.Failed,
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // ERROR_CANCELLED: the user said no
        {
            return Task.FromResult(ActionOutcome.Cancelled);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine($"Action {action.Id} failed for {item.Path}: {ex}");
            return Task.FromResult(ActionOutcome.Failed);
        }
    }

    // The path came from the index: it may have been deleted since.
    private static ActionOutcome Open(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            return ActionOutcome.Failed;
        }

        Foreground.AllowAny();
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        return ActionOutcome.Launched;
    }

    private static ActionOutcome ShowInExplorer(string path)
    {
        Foreground.AllowAny();
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        using var process = Process.Start(new ProcessStartInfo(explorer, $"/select,\"{path}\"") { UseShellExecute = false });
        return ActionOutcome.Launched;
    }

    private static ActionOutcome Copy(string text)
    {
        ClipboardText.Set(text);
        return ActionOutcome.Copied;
    }

    public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
        _sta.InvokeAsync(() => ShellIcons.Get(iconKey == ScopeIconKey ? Explorer : iconKey, size));

    public void Dispose() => _sta.Dispose();
}
