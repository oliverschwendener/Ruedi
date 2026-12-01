using System.Security.Cryptography;

namespace Ruedi.Bookmarks.Core;

/// <summary>What bookmarks show as their icon: a setting of the feature.</summary>
public static class BookmarkIcons
{
    /// <summary>Where the choice is stored in the feature's settings.</summary>
    public const string SettingKey = "icons";

    /// <summary>The icon of the browser the bookmark is from; the default.</summary>
    public const string Browser = "browser";

    /// <summary>The website's own icon (favicon) where the browser has one, else the browser's.</summary>
    public const string Website = "website";

    /// <summary>Icon keys of favicons start with this; a browser's icon key is its ID.</summary>
    public const string FaviconKeyPrefix = "favicon:";

    /// <summary>
    /// The icon key of a favicon: derived from the image, so it stays the same across reloads (the launcher caches
    /// icons by key) and one image shared by many bookmarks is decoded once.
    /// </summary>
    public static string FaviconKey(byte[] image) =>
        FaviconKeyPrefix + Convert.ToHexString(SHA256.HashData(image), 0, 16);
}

/// <summary>One image of a page's favicon, as a browser's <c>Favicons</c> database stores it.</summary>
/// <param name="PageUrl">The page the icon belongs to (<c>icon_mapping.page_url</c>).</param>
/// <param name="IconId">The icon (<c>favicon_bitmaps.icon_id</c>); one icon has an image per size.</param>
/// <param name="Width">The image's width in pixels.</param>
/// <param name="Image">The image, usually PNG.</param>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1819", Justification = "A database row's image bytes, decoded once.")]
public sealed record FaviconRow(string PageUrl, long IconId, int Width, byte[] Image);

/// <summary>
/// The favicons of one browser profile, and which one a bookmarked page shows: the icon of that exact page if the
/// browser has one, else the icon of another page on the same site (the site's start page, by the shortest address),
/// so a bookmark of a page that was never visited still gets its site's icon.
/// </summary>
public sealed class FaviconIndex
{
    /// <summary>
    /// The largest image used; bigger ones (touch icons) are only taken when there is nothing smaller. The launcher
    /// shows icons at 24 px, 48 px on a high-DPI screen.
    /// </summary>
    public const int MaxSize = 256;

    public static readonly FaviconIndex Empty = new([], [], []);

    private readonly Dictionary<string, long> _byPage;
    private readonly Dictionary<string, long> _byHost;
    private readonly Dictionary<long, byte[]> _images;

    private FaviconIndex(Dictionary<string, long> byPage, Dictionary<string, long> byHost, Dictionary<long, byte[]> images)
    {
        _byPage = byPage;
        _byHost = byHost;
        _images = images;
    }

    public static FaviconIndex Build(IEnumerable<FaviconRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        var byPage = new Dictionary<string, long>(StringComparer.Ordinal);
        var hostPages = new Dictionary<string, (string Page, long IconId)>(StringComparer.OrdinalIgnoreCase);
        var best = new Dictionary<long, (int Width, byte[] Image)>();
        foreach (var row in rows)
        {
            if (row.Image.Length == 0)
            {
                continue;
            }

            byPage.TryAdd(row.PageUrl, row.IconId);
            if (HostOf(row.PageUrl) is { } host
                && (!hostPages.TryGetValue(host, out var current) || row.PageUrl.Length < current.Page.Length))
            {
                hostPages[host] = (row.PageUrl, row.IconId);
            }

            if (!best.TryGetValue(row.IconId, out var image) || IsBetter(row.Width, image.Width))
            {
                best[row.IconId] = (row.Width, row.Image);
            }
        }

        return new FaviconIndex(
            byPage,
            hostPages.ToDictionary(static p => p.Key, static p => p.Value.IconId, StringComparer.OrdinalIgnoreCase),
            best.ToDictionary(static b => b.Key, static b => b.Value.Image));
    }

    /// <summary>The image <paramref name="url"/> shows, or null when the browser has no icon for it or its site.</summary>
    public byte[]? Find(string url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (_byPage.TryGetValue(url, out var iconId) || (HostOf(url) is { } host && _byHost.TryGetValue(host, out iconId)))
        {
            return _images.GetValueOrDefault(iconId);
        }

        return null;
    }

    // The largest image up to MaxSize; above it, the smallest.
    private static bool IsBetter(int width, int current) =>
        width <= MaxSize ? current > MaxSize || width > current : current > MaxSize && width < current;

    /// <summary>"github.com" for "https://www.github.com/x"; null for anything without a host.</summary>
    private static string? HostOf(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            return null;
        }

        return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
    }
}
