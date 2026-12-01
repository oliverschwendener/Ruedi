using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.UI.Dispatching;
using Microsoft.Win32;
using Ruedi.Bookmarks.Core;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;
using Ruedi.Platform;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Ruedi.Bookmarks;

/// <summary>
/// Bookmarks of every profile of the Chromium-based browsers in <see cref="ChromiumBrowser.All"/> (Edge, Chrome,
/// Brave, Vivaldi, Opera, Opera GX), except the ones turned off in its settings. Small and in memory like apps: read
/// once, and again whenever a browser saves its bookmarks. Each bookmark shows its browser's icon or, if the user chose
/// so, its website's icon from the browser's <c>Favicons</c> database (<see cref="FaviconIndex"/>).
/// </summary>
public sealed class BookmarksProvider : ISearchProvider, IDisposable
{
    // Browsers rewrite the file in several steps; one reload after they're done is enough.
    private static readonly TimeSpan ChangeDebounce = TimeSpan.FromSeconds(1);

    // The SQLite in Windows (winsqlite3.dll), so no native library has to ship with the app.
    private static readonly Lazy<bool> SqliteReady = new(static () =>
    {
        SQLitePCL.raw.SetProvider(new SQLitePCL.SQLite3Provider_winsqlite3());
        return true;
    });

    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly DispatcherQueueTimer _debounce;
    private readonly StaWorker _sta = new("Ruedi.BookmarkIcons");
    private readonly FeatureSettings _settings;
    private readonly ChoiceSetting _iconsSetting;
    private readonly ChecklistSetting _browsersSetting;
    private Task<Snapshot>? _snapshot;

    /// <summary>What a load produced: the results, and the favicon images their icon keys refer to.</summary>
    private sealed record Snapshot(IReadOnlyList<SearchResult> Results, IReadOnlyDictionary<string, byte[]> Favicons);

    /// <summary>The ID the provider's results and settings are stored under.</summary>
    public const string ProviderId = BookmarkResults.ProviderId;

    /// <param name="settings">This feature's settings (<see cref="ProviderId"/>): icons, and which browsers to read.</param>
    public BookmarksProvider(DispatcherQueue dispatcherQueue, FeatureSettings settings)
    {
        _settings = settings;
        _iconsSetting = new ChoiceSetting(
            BookmarkIcons.SettingKey,
            Strings.Get("Setting_Icons"),
            Strings.Get("Setting_IconsDescription"),
            [
                new SettingOption(BookmarkIcons.Browser, Strings.Get("Setting_IconsBrowser")),
                new SettingOption(BookmarkIcons.Website, Strings.Get("Setting_IconsWebsite")),
            ],
            BookmarkIcons.Browser);
        _browsersSetting = new ChecklistSetting(
            "excludedBrowsers",
            Strings.Get("Setting_Browsers"),
            Strings.Get("Setting_BrowsersDescription"),
            [.. ChromiumBrowser.All.Select(static b => new SettingOption(b.Id, b.Name))]);
        _settings.Changed += (_, key) =>
        {
            if (key == _browsersSetting.Key || key == _iconsSetting.Key)
            {
                _snapshot = null;
                ResultsChanged?.Invoke(this, EventArgs.Empty);
            }
        };

        _debounce = dispatcherQueue.CreateTimer();
        _debounce.Interval = ChangeDebounce;
        _debounce.IsRepeating = false;
        _debounce.Tick += (_, _) =>
        {
            _snapshot = null;
            ResultsChanged?.Invoke(this, EventArgs.Empty);
        };

        foreach (var browser in ChromiumBrowser.All)
        {
            Watch(DataFolder(browser), dispatcherQueue);
        }
    }

    public string Id => BookmarkResults.ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // FavoriteList

    public IReadOnlyList<FeatureSetting> Settings => [_iconsSetting, _browsersSetting];

    public event EventHandler? ResultsChanged;

    public async Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken)
    {
        // Read on the UI thread, where settings change; the load itself runs in the background.
        var browsers = ChromiumBrowser.All.Where(b => _settings.IsChecked(_browsersSetting, b.Id)).ToList();
        var favicons = _settings.GetChoice(_iconsSetting) == BookmarkIcons.Website;
        var snapshot = _snapshot ??= Task.Run(() => Load(browsers, favicons), CancellationToken.None);
        IReadOnlyList<SearchResult> all;
        try
        {
            all = (await snapshot).Results;
        }
        catch
        {
            // Don't keep a failed load around; the next query tries again.
            if (_snapshot == snapshot)
            {
                _snapshot = null;
            }

            throw;
        }

        cancellationToken.ThrowIfCancellationRequested();
        return BookmarkResults.Search(all, query);
    }

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        BookmarkResults.BookmarkOf(result) is null ? [] : BookmarkActions.All;

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (BookmarkResults.BookmarkOf(result) is not { } bookmark)
        {
            return Task.FromResult(ActionOutcome.Failed);
        }

        try
        {
            return Task.FromResult(action switch
            {
                _ when action == BookmarkActions.Open => Open(bookmark.Url),
                _ when action == BookmarkActions.CopyUrl => Copy(bookmark.Url),
                _ when action == BookmarkActions.CopyTitle => Copy(bookmark.Title),
                _ => ActionOutcome.Failed,
            });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine($"Action {action.Id} failed for {bookmark.Url}: {ex}");
            return Task.FromResult(ActionOutcome.Failed);
        }
    }

    /// <summary>
    /// A favicon (<see cref="BookmarkIcons.FaviconKey"/>) from the latest load, or a browser's icon (the key is the
    /// browser's ID).
    /// </summary>
    public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken)
    {
        if (iconKey.StartsWith(BookmarkIcons.FaviconKeyPrefix, StringComparison.Ordinal))
        {
#pragma warning disable CA1849 // .Result only after IsCompletedSuccessfully: it never blocks.
            return _snapshot is { IsCompletedSuccessfully: true } snapshot && snapshot.Result.Favicons.TryGetValue(iconKey, out var image)
                ? DecodeAsync(image, size)
                : Task.FromResult<IconPixels?>(null);
#pragma warning restore CA1849
        }

        var browser = ChromiumBrowser.All.FirstOrDefault(b => b.Id == iconKey);
        var path = browser is null ? null : ExecutablePath(browser);
        return path is null
            ? Task.FromResult<IconPixels?>(null)
            : _sta.InvokeAsync(() => ShellIcons.Get(path, size));
    }

    /// <summary>
    /// The bookmarks of <paramref name="browsers"/> (the ones turned on in the settings), with their websites' icons if
    /// <paramref name="favicons"/>; a missing browser or an unreadable file just contributes nothing.
    /// </summary>
    private static Snapshot Load(IReadOnlyList<ChromiumBrowser> browsers, bool favicons)
    {
        var bookmarks = new List<Bookmark>();
        var images = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var browser in browsers)
        {
            var dataFolder = DataFolder(browser);
            if (!Directory.Exists(dataFolder))
            {
                continue;
            }

            foreach (var file in browser.BookmarkFileCandidates(dataFolder, Subfolders))
            {
                List<Bookmark> parsed;
                try
                {
                    if (!File.Exists(file))
                    {
                        continue;
                    }

                    parsed = BookmarkParser.Parse(File.ReadAllText(file), browser.Id);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    Debug.WriteLine($"Bookmarks in {file} unreadable: {ex.Message}");
                    continue;
                }

                if (favicons && parsed.Count > 0)
                {
                    // The profile's favicons are next to its bookmarks.
                    var index = ReadFavicons(Path.Combine(Path.GetDirectoryName(file)!, FaviconsFileName));
                    parsed = parsed.ConvertAll(bookmark => WithFavicon(bookmark, index, images));
                }

                bookmarks.AddRange(parsed);
            }
        }

        return new Snapshot(BookmarkResults.FromBookmarks(bookmarks), images);
    }

    private const string FaviconsFileName = "Favicons";

    private static Bookmark WithFavicon(Bookmark bookmark, FaviconIndex index, Dictionary<string, byte[]> images)
    {
        if (index.Find(bookmark.Url) is not { } image)
        {
            return bookmark;
        }

        var key = BookmarkIcons.FaviconKey(image);
        images.TryAdd(key, image);
        return bookmark with { FaviconKey = key };
    }

    /// <summary>
    /// The favicons in a profile's <c>Favicons</c> database. Read from a copy: the browser keeps the file open while
    /// it runs. A missing or unreadable database gives no favicons (the bookmarks show their browser's icon).
    /// </summary>
    private static FaviconIndex ReadFavicons(string path)
    {
        if (!File.Exists(path))
        {
            return FaviconIndex.Empty;
        }

        _ = SqliteReady.Value;
        var copy = Path.Combine(Path.GetTempPath(), $"Ruedi-Favicons-{Guid.NewGuid():N}.db");
        try
        {
            File.Copy(path, copy);
            var connection = new SqliteConnectionStringBuilder { DataSource = copy, Mode = SqliteOpenMode.ReadOnly, Pooling = false };
            using var database = new SqliteConnection(connection.ToString());
            database.Open();
            using var command = database.CreateCommand();
            command.CommandText = """
                SELECT m.page_url, b.icon_id, b.width, b.image_data
                FROM icon_mapping m JOIN favicon_bitmaps b ON b.icon_id = m.icon_id
                WHERE b.image_data IS NOT NULL
                """;
            var rows = new List<FaviconRow>();
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    rows.Add(new FaviconRow(reader.GetString(0), reader.GetInt64(1), reader.GetInt32(2), (byte[])reader.GetValue(3)));
                }
            }

            return FaviconIndex.Build(rows);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException or InvalidCastException)
        {
            Debug.WriteLine($"Favicons in {path} unreadable: {ex.Message}");
            return FaviconIndex.Empty;
        }
        finally
        {
            try
            {
                File.Delete(copy);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Debug.WriteLine($"Temporary copy {copy} not deleted: {ex.Message}");
            }
        }
    }

    /// <summary>A favicon image (PNG, or anything else Windows decodes) scaled to <paramref name="size"/> pixels.</summary>
    private static async Task<IconPixels?> DecodeAsync(byte[] image, int size)
    {
        try
        {
            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(image.AsBuffer());
            stream.Seek(0);
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var transform = new BitmapTransform
            {
                ScaledWidth = (uint)size,
                ScaledHeight = (uint)size,
                InterpolationMode = BitmapInterpolationMode.Fant,
            };
            var pixels = await decoder.GetPixelDataAsync(
                BitmapPixelFormat.Bgra8,
                BitmapAlphaMode.Premultiplied,
                transform,
                ExifOrientationMode.IgnoreExifOrientation,
                ColorManagementMode.DoNotColorManage);
            return new IconPixels(size, size, pixels.DetachPixelData());
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            Debug.WriteLine($"Favicon not decodable: {ex.Message}");
            return null;
        }
    }

    private static string DataFolder(ChromiumBrowser browser) => Environment.ExpandEnvironmentVariables(browser.DataFolder);

    private static IEnumerable<string> Subfolders(string folder)
    {
        try
        {
            return Directory.Exists(folder) ? Directory.EnumerateDirectories(folder).ToList() : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// Where the browser is installed: its usual per-user location if it's there, else as registered for "Run"
    /// (per user first, then per machine).
    /// </summary>
    private static string? ExecutablePath(ChromiumBrowser browser)
    {
        if (browser.ExecutableFallback is { } usual && Environment.ExpandEnvironmentVariables(usual) is var expanded && File.Exists(expanded))
        {
            return expanded;
        }

        var key = $@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\{browser.ExecutableName}";
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var appPath = hive.OpenSubKey(key);
            if (appPath?.GetValue(null) is string path && File.Exists(path.Trim('"')))
            {
                return path.Trim('"');
            }
        }

        return null;
    }

    private void Watch(string userData, DispatcherQueue dispatcherQueue)
    {
        if (!Directory.Exists(userData))
        {
            return;
        }

        // Only files named "Bookmarks", in any profile; browsers replace the file via a rename.
        var watcher = new FileSystemWatcher(userData, ChromiumBrowser.BookmarksFileName)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
        };
        FileSystemEventHandler handler = (_, _) => dispatcherQueue.TryEnqueue(ScheduleChanged);
        watcher.Created += handler;
        watcher.Changed += handler;
        watcher.Deleted += handler;
        watcher.Renamed += (_, _) => dispatcherQueue.TryEnqueue(ScheduleChanged);
        watcher.EnableRaisingEvents = true;
        _watchers.Add(watcher);
    }

    private void ScheduleChanged()
    {
        _debounce.Stop();
        _debounce.Start();
    }

    private static ActionOutcome Open(string url)
    {
        // Parsed bookmarks are always http(s); checked again because the shell would run anything else.
        if (!BookmarkParser.IsOpenable(url))
        {
            return ActionOutcome.Failed;
        }

        Foreground.AllowAny();
        using var process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        return ActionOutcome.Launched;
    }

    private static ActionOutcome Copy(string text)
    {
        ClipboardText.Set(text);
        return ActionOutcome.Copied;
    }

    public void Dispose()
    {
        _debounce.Stop();
        foreach (var watcher in _watchers)
        {
            watcher.Dispose();
        }

        _watchers.Clear();
        _sta.Dispose();
    }
}
