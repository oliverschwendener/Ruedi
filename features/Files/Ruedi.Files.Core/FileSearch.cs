using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Files.Core;

/// <summary>A file or folder the Windows Search index found.</summary>
/// <param name="Path">
/// Its real path, for opening and copying: "C:\Users\me\Documents\Budget 2026.xlsx". Not what Explorer displays,
/// which is translated ("C:\Benutzer\…").
/// </param>
/// <param name="Name">Its name as File Explorer shows it (translated for special folders and shortcuts).</param>
/// <param name="Folder">The folder it is in, as File Explorer shows it.</param>
/// <param name="IsFolder">A folder rather than a file.</param>
public sealed record FileItem(string Path, string Name, string Folder, bool IsFolder)
{
    /// <summary>An item known only by its path: name and folder taken from it.</summary>
    public static FileItem FromPath(string path, bool isFolder)
    {
        var trimmed = path.Length > 3 ? path.TrimEnd('\\') : path;
        var name = System.IO.Path.GetFileName(trimmed);
        return new FileItem(path, name.Length > 0 ? name : path, System.IO.Path.GetDirectoryName(trimmed) ?? string.Empty, isFolder);
    }
}

/// <summary>
/// Turns what the user types into a query of the Windows Search index (its SQL dialect, run through the OLE DB
/// provider Search.CollatorDSO), and the rows it returns into results.
/// </summary>
public static class FileSearch
{
    public const string ProviderId = "files";

    /// <summary>
    /// The setting (in this feature's settings) that makes every main search suggest searching files for what was
    /// typed (<see cref="SearchScope.QueryTitle"/>). On by default.
    /// </summary>
    public const string QueryEntryKey = "queryEntry";

    /// <summary>How many files and folders a search shows at most: enough to scroll, few enough to stay fast.</summary>
    public const int MaxResults = 40;

    /// <summary>
    /// The columns <see cref="Query"/> asks for, in this order: the item's URL (the real path), its name and folder as
    /// Explorer displays them, and its attributes.
    /// </summary>
    public static readonly IReadOnlyList<string> Columns =
        ["System.ItemUrl", "System.ItemNameDisplay", "System.ItemFolderPathDisplay", "System.FileAttributes"];

    private const uint DirectoryAttribute = 0x10; // FILE_ATTRIBUTE_DIRECTORY

    /// <summary>
    /// The index query for <paramref name="text"/>, or null when there is nothing to search for. Every word must
    /// start a word of the file name ("bud 26" finds "Budget 2026.xlsx"), like titles match elsewhere in Ruedi;
    /// the index ranks the matches. Only files and folders (not mail or other indexed items).
    /// </summary>
    public static string? Query(string text, int max = MaxResults)
    {
        var words = Words(text);
        if (words.Count == 0)
        {
            return null;
        }

        var conditions = string.Join(" AND ", words.Select(static w => $"CONTAINS(System.FileName, '\"{w}*\"')"));
        return $"SELECT TOP {max} {string.Join(", ", Columns)} FROM SYSTEMINDEX " +
               $"WHERE SCOPE='file:' AND {conditions} ORDER BY System.Search.Rank DESC";
    }

    /// <summary>
    /// The words of <paramref name="text"/>, made safe for a CONTAINS phrase: quotes, wildcards and the SQL string
    /// delimiter are dropped (they'd change the query, not what it looks for).
    /// </summary>
    public static IReadOnlyList<string> Words(string text) =>
        text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(static w => new string(w.Where(static c => c is not ('"' or '\'' or '*' or '?')).ToArray()))
            .Where(static w => w.Length > 0)
            .ToList();

    /// <summary>
    /// A row of the index (<see cref="Columns"/>; null where the index has nothing), or null when its URL isn't a
    /// local or network path.
    /// </summary>
    public static FileItem? ToItem(string? url, string? name, string? folder, uint? attributes)
    {
        if (PathOf(url) is not { } path)
        {
            return null;
        }

        var isFolder = attributes is { } a && (a & DirectoryAttribute) != 0;
        var fromPath = FileItem.FromPath(path, isFolder);
        return fromPath with
        {
            Name = string.IsNullOrEmpty(name) ? fromPath.Name : name,
            Folder = string.IsNullOrEmpty(folder) ? fromPath.Folder : folder,
        };
    }

    /// <summary>
    /// The real path in an index URL: "file:C:/Users/me/a b.txt" → "C:\Users\me\a b.txt",
    /// "file://server/share/x" → "\\server\share\x". The index writes them unescaped.
    /// </summary>
    public static string? PathOf(string? url)
    {
        if (url is null || !url.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var path = url["file:".Length..].Replace('/', '\\');
        return path.Length == 0 ? null : path;
    }

    /// <summary>
    /// The path is the result ID, so a favorite or hidden file stays one. Each file shows its own icon (by path):
    /// a document its app's icon, an .exe its own.
    /// </summary>
    public static SearchResult ToResult(FileItem item) =>
        new(ProviderId, item.Path, item.Name)
        {
            Subtitle = item.Folder,
            IconKey = item.Path,
            Data = item,
        };

    public static FileItem? ItemOf(SearchResult result) => result.Data as FileItem;
}

/// <summary>The actions a file or folder gets; the first one runs on Enter.</summary>
public static class FileActions
{
    private const uint Enter = 0x0D;

    public static readonly ResultAction Open = new(
        "open", "Action_Open", "\uE8A7", ActionEffect.Opens, new HotkeyGesture(HotkeyModifiers.None, Enter)); // OpenInNewWindow

    /// <summary>A File Explorer window with the item selected (like "Open file location"). Ctrl+Shift+E, as for apps.</summary>
    public static readonly ResultAction ShowInExplorer = new(
        "showInExplorer", "Action_ShowInExplorer", "\uE838", ActionEffect.Opens, // FolderOpen
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'E'));

    public static readonly ResultAction CopyPath = new(
        "copyPath", "Action_CopyPath", "\uE8C8", ActionEffect.Copies, // Copy
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

    public static readonly ResultAction CopyName = new("copyName", "Action_CopyName", "\uE8C8", ActionEffect.Copies);

    public static readonly IReadOnlyList<ResultAction> All = [Open, ShowInExplorer, CopyPath, CopyName];

    /// <summary>The text a copy action puts on the clipboard, or null if <paramref name="action"/> isn't one.</summary>
    public static string? TextFor(FileItem item, ResultAction action) =>
        action == CopyPath ? item.Path
        : action == CopyName ? item.Name
        : null;
}
