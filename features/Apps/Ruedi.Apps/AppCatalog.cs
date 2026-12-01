using Microsoft.UI.Dispatching;
using Ruedi.Apps.Core;
using Ruedi.Core.Imaging;
using Ruedi.Platform;
using Windows.ApplicationModel;

namespace Ruedi.Apps;

/// <summary>Loads installed apps and their icons off the UI thread and reports when the set of apps changes.</summary>
internal sealed class AppCatalog : IDisposable
{
    private static readonly TimeSpan ChangeDebounce = TimeSpan.FromSeconds(2);

    private readonly StaWorker _sta = new("Ruedi.Shell");
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly DispatcherQueueTimer _debounce;
    private readonly DispatcherQueue _dispatcherQueue;
    private PackageCatalog? _packageCatalog;

    /// <summary>Raised on the UI thread (debounced) when apps were installed, removed or updated.</summary>
    public event EventHandler? AppsChanged;

    public AppCatalog(DispatcherQueue dispatcherQueue)
    {
        _dispatcherQueue = dispatcherQueue;
        _debounce = dispatcherQueue.CreateTimer();
        _debounce.Interval = ChangeDebounce;
        _debounce.IsRepeating = false;
        _debounce.Tick += (_, _) => AppsChanged?.Invoke(this, EventArgs.Empty);

        WatchStartMenuFolders(dispatcherQueue);
        WatchPackages(dispatcherQueue);
    }

    public Task<List<AppTarget>> LoadAppsAsync() => _sta.InvokeAsync(ShellAppsFolder.Enumerate);

    public Task<IconPixels?> LoadIconAsync(string appId, int size) => _sta.InvokeAsync(() => ShellAppsFolder.GetIcon(appId, size));

    private void WatchStartMenuFolders(DispatcherQueue dispatcherQueue)
    {
        string[] folders =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
            Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        ];

        foreach (var folder in folders.Where(Directory.Exists))
        {
            var watcher = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite,
            };
            FileSystemEventHandler handler = (_, _) => dispatcherQueue.TryEnqueue(ScheduleChanged);
            watcher.Created += handler;
            watcher.Deleted += handler;
            watcher.Changed += handler;
            watcher.Renamed += (_, _) => dispatcherQueue.TryEnqueue(ScheduleChanged);
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }
    }

    private void WatchPackages(DispatcherQueue dispatcherQueue)
    {
        try
        {
            _packageCatalog = PackageCatalog.OpenForCurrentUser();
            _packageCatalog.PackageInstalling += (_, e) => OnPackageChange(e.IsComplete);
            _packageCatalog.PackageUninstalling += (_, e) => OnPackageChange(e.IsComplete);
            _packageCatalog.PackageUpdating += (_, e) => OnPackageChange(e.IsComplete);
        }
#pragma warning disable CA1031 // Without package identity OpenForCurrentUser throws various WinRT errors; shortcuts still work.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Requires package identity; without it we still pick up Start menu shortcut changes.
            System.Diagnostics.Debug.WriteLine($"PackageCatalog unavailable: {ex.Message}");
        }
    }

    private void OnPackageChange(bool isComplete)
    {
        if (isComplete)
        {
            _dispatcherQueue.TryEnqueue(ScheduleChanged);
        }
    }

    private void ScheduleChanged()
    {
        _debounce.Stop();
        _debounce.Start();
    }

    public void Dispose()
    {
        _debounce.Stop();
        foreach (var watcher in _watchers)
        {
            watcher.Dispose();
        }

        _sta.Dispose();
    }
}
