using System.Text.Json;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Bookmarks.Core;

/// <summary>Where a browser keeps its profiles.</summary>
public enum ProfileLayout
{
    /// <summary>Chrome style: a "User Data" folder with one subfolder per profile ("Default", "Profile 1", …).</summary>
    UserData,

    /// <summary>
    /// Opera style: the main profile is the data folder itself; further profiles are in
    /// <c>_side_profiles\&lt;name&gt;</c>.
    /// </summary>
    Opera,
}

/// <summary>A Chromium-based browser whose bookmarks Ruedi reads.</summary>
/// <param name="Id">Short, stable ID; also the icon key of its bookmarks and what the settings store.</param>
/// <param name="Name">Product name, shown in the settings.</param>
/// <param name="DataFolder">Where its profiles are, with environment variables (%LOCALAPPDATA%, %APPDATA%).</param>
/// <param name="Layout">How profiles are arranged in <paramref name="DataFolder"/>.</param>
/// <param name="ExecutableName">Looked up under "App Paths" in the registry for the browser's icon.</param>
/// <param name="ExecutableFallback">
/// Where the executable usually is (per-user installs); checked before "App Paths", which can't tell Opera and
/// Opera GX apart (both register opera.exe). Environment variables allowed.
/// </param>
public sealed record ChromiumBrowser(
    string Id, string Name, string DataFolder, ProfileLayout Layout, string ExecutableName, string? ExecutableFallback = null)
{
    /// <summary>
    /// Supported browsers, in the order duplicates are resolved (the first one's copy of a URL wins). Adding another
    /// Chromium-based browser is one line here.
    /// </summary>
    public static readonly IReadOnlyList<ChromiumBrowser> All =
    [
        new("edge", "Microsoft Edge", @"%LOCALAPPDATA%\Microsoft\Edge\User Data", ProfileLayout.UserData, "msedge.exe"),
        new("chrome", "Google Chrome", @"%LOCALAPPDATA%\Google\Chrome\User Data", ProfileLayout.UserData, "chrome.exe",
            @"%LOCALAPPDATA%\Google\Chrome\Application\chrome.exe"),
        new("brave", "Brave", @"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\User Data", ProfileLayout.UserData, "brave.exe",
            @"%LOCALAPPDATA%\BraveSoftware\Brave-Browser\Application\brave.exe"),
        new("vivaldi", "Vivaldi", @"%LOCALAPPDATA%\Vivaldi\User Data", ProfileLayout.UserData, "vivaldi.exe",
            @"%LOCALAPPDATA%\Vivaldi\Application\vivaldi.exe"),
        new("opera", "Opera", @"%APPDATA%\Opera Software\Opera Stable", ProfileLayout.Opera, "opera.exe",
            @"%LOCALAPPDATA%\Programs\Opera\opera.exe"),
        new("operaGx", "Opera GX", @"%APPDATA%\Opera Software\Opera GX Stable", ProfileLayout.Opera, "opera.exe",
            @"%LOCALAPPDATA%\Programs\Opera GX\opera.exe"),
    ];

    /// <summary>Name of the bookmarks file in each profile folder.</summary>
    public const string BookmarksFileName = "Bookmarks";

    /// <summary>Folder Opera keeps additional profiles in, inside its data folder.</summary>
    public const string OperaSideProfiles = "_side_profiles";

    /// <summary>
    /// Every place a bookmarks file may be, given the expanded <paramref name="dataFolder"/> and a way to list a
    /// folder's subfolders (empty for a missing folder). Callers check which of them exist.
    /// </summary>
    public IEnumerable<string> BookmarkFileCandidates(string dataFolder, Func<string, IEnumerable<string>> subfolders)
    {
        IEnumerable<string> profiles = Layout switch
        {
            ProfileLayout.Opera =>
                [dataFolder, .. subfolders(Path.Combine(dataFolder, OperaSideProfiles)).Order(StringComparer.OrdinalIgnoreCase)],
            ProfileLayout.UserData => subfolders(dataFolder).Order(StringComparer.OrdinalIgnoreCase),
            _ => throw new InvalidOperationException($"Unknown profile layout {Layout}."),
        };

        return profiles.Select(static profile => Path.Combine(profile, BookmarksFileName));
    }
}

/// <summary>One bookmark: what the list shows and what its actions need.</summary>
public sealed record Bookmark(string Title, string Url, string BrowserId)
{
    /// <summary>
    /// The icon it shows (<see cref="BookmarkIcons.FaviconKey"/>) when it shows its website's; null for its browser's.
    /// </summary>
    public string? FaviconKey { get; init; }
}

/// <summary>Reads the JSON <c>Bookmarks</c> file Chromium-based browsers keep per profile.</summary>
public static class BookmarkParser
{
    /// <summary>
    /// Every openable bookmark in the file, depth-first in the browser's order (bookmarks bar, other, mobile).
    /// Skips folders' own entries, bookmarklets (<c>javascript:</c>) and internal pages (<c>edge://</c>, …).
    /// </summary>
    /// <exception cref="JsonException">The file isn't valid JSON.</exception>
    public static List<Bookmark> Parse(string json, string browserId)
    {
        var bookmarks = new List<Bookmark>();
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("roots", out var roots)
            && roots.ValueKind == JsonValueKind.Object)
        {
            foreach (var root in roots.EnumerateObject())
            {
                Collect(root.Value, browserId, bookmarks);
            }
        }

        return bookmarks;
    }

    /// <summary>Only web pages: opening anything else via the shell could run a program.</summary>
    public static bool IsOpenable(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

    private static void Collect(JsonElement node, string browserId, List<Bookmark> bookmarks)
    {
        if (node.ValueKind != JsonValueKind.Object)
        {
            return;
        }

        var type = GetString(node, "type");
        if (type == "url")
        {
            var url = GetString(node, "url");
            if (url is not null && IsOpenable(url))
            {
                var name = GetString(node, "name");
                bookmarks.Add(new Bookmark(string.IsNullOrWhiteSpace(name) ? url : name.Trim(), url, browserId));
            }

            return;
        }

        if (node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
        {
            foreach (var child in children.EnumerateArray())
            {
                Collect(child, browserId, bookmarks);
            }
        }
    }

    private static string? GetString(JsonElement node, string name) =>
        node.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}

/// <summary>Bookmarks as search results.</summary>
public static class BookmarkResults
{
    public const string ProviderId = "bookmarks";

    /// <summary>
    /// One result per URL (the same page bookmarked in several browsers or profiles shows once; the first copy
    /// wins), alphabetical by title: what the list shows without a search term.
    /// </summary>
    public static List<SearchResult> FromBookmarks(IEnumerable<Bookmark> bookmarks)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var results = bookmarks.Where(b => seen.Add(b.Url)).Select(ToResult);
        return SearchRanking.Filter(results, null, static r => r.Title);
    }

    /// <summary>The URL is the ID, so a favorite survives renaming the bookmark or moving it to another browser.</summary>
    public static SearchResult ToResult(Bookmark bookmark) =>
        new(ProviderId, bookmark.Url, bookmark.Title)
        {
            Subtitle = HostOf(bookmark.Url),
            IconKey = bookmark.FaviconKey ?? bookmark.BrowserId,
            Data = bookmark,
        };

    public static Bookmark? BookmarkOf(SearchResult result) => result.Data as Bookmark;

    /// <summary>
    /// Matches by title (ranked with <see cref="SearchRanking"/>) and then by URL ("github.com/oli"), so a page can be
    /// found by its address too. An empty query returns everything.
    /// </summary>
    public static List<SearchResult> Search(IReadOnlyList<SearchResult> all, string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return all.ToList();
        }

        var results = SearchRanking.Filter(all, query, static r => r.Title);
        var term = query.Trim();
        if (!term.Contains(' ', StringComparison.Ordinal))
        {
            var byTitle = results.ToHashSet();
            results.AddRange(all.Where(r =>
                !byTitle.Contains(r) && BookmarkOf(r)?.Url.Contains(term, StringComparison.OrdinalIgnoreCase) == true));
        }

        return results;
    }

    /// <summary>"github.com" for "https://www.github.com/x": short enough to show next to the title.</summary>
    public static string? HostOf(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            return null;
        }

        return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
    }
}

/// <summary>The actions a bookmark gets; the first one runs on Enter.</summary>
public static class BookmarkActions
{
    private const uint Enter = 0x0D;

    public static readonly ResultAction Open = new(
        "open", "Action_OpenInBrowser", "", ActionEffect.Opens, new HotkeyGesture(HotkeyModifiers.None, Enter));

    public static readonly ResultAction CopyUrl = new(
        "copyUrl", "Action_CopyUrl", "", ActionEffect.Copies,
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

    public static readonly ResultAction CopyTitle = new("copyTitle", "Action_CopyTitle", "", ActionEffect.Copies);

    public static readonly IReadOnlyList<ResultAction> All = [Open, CopyUrl, CopyTitle];
}
