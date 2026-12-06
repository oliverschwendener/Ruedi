using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Ruedi.Apps;
using Ruedi.Bookmarks;
using Ruedi.Calculator;
using Ruedi.Colors;
using Ruedi.Conversions;
using Ruedi.Core.Commands;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;
using Ruedi.Files;
using Ruedi.Files.Core;
using Ruedi.Services;
using Ruedi.SystemCommands;
using Ruedi.Translator;
using Ruedi.ViewModels;
using Ruedi.WebSearch;
using Ruedi.WindowsSettings;

namespace Ruedi;

/// <summary>
/// Background app: owns the tray icon, the global hotkey, the (usually hidden) launcher window
/// and, on demand, the settings window.
/// </summary>
public sealed partial class App : Application, IDisposable
{
    private LauncherWindow? _window;
    private SettingsWindow? _settingsWindow;
    private NativeHost? _host;
    private IReadOnlyList<ISearchProvider> _providers = [];
    private SettingsService? _settings;
    private LauncherViewModel? _viewModel;
    private DispatcherQueue? _dispatcherQueue;

    public App()
    {
        InitializeComponent();

        // Ruedi lives in the tray: closing the settings window must never end the process.
        DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000", Justification = "The providers are owned by _providers and disposed in Dispose.")]
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _settings = new SettingsService(GetSettingsPath());
        // Before any window or feature loads a string: they're read once, so a change waits for the next start.
        ApplyLanguage(_settings.AppliedLanguage);
        _settings.AppearanceChanged += (_, _) => ApplyAppearance();

        // Search sources. A new source is one provider class plus one entry here; each also gets its own page in
        // the settings window. A source with settings of its own gets them under its provider ID.
        _providers =
        [
            new AppsProvider(_dispatcherQueue),
            new BookmarksProvider(_dispatcherQueue, _settings.Feature(BookmarksProvider.ProviderId)),
            new FilesProvider(_settings.Feature(FileSearch.ProviderId)),
            new WebSearchProvider(_dispatcherQueue, _settings.Feature(WebSearchProvider.ProviderId)),
            new TranslatorProvider(_settings.Feature(TranslatorProvider.ProviderId)),
            new WindowsSettingsProvider(),
            new CalculatorProvider(),
            new ConversionsProvider(),
            new ColorsProvider(),
            new SystemCommandsProvider(),
            new RuediCommandsProvider(_dispatcherQueue, new Dictionary<RuediCommand, Action>
            {
                [RuediCommand.OpenSettings] = () => OpenSettings(),
                [RuediCommand.ResetPosition] = () => _window?.ResetPosition(),
                [RuediCommand.Quit] = Quit,
            }),
        ];

        _viewModel = new LauncherViewModel(_providers, _settings);
        _window = new LauncherWindow(_viewModel);
        _window.SettingsRequested += (_, _) => OpenSettings();
        _window.SourceSettingsRequested += (_, providerId) => OpenSettings(providerId);

        var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
        _host = new NativeHost(
            Path.Combine(assets, "TrayIcon.LightTaskbar.ico"),
            Path.Combine(assets, "TrayIcon.DarkTaskbar.ico"));
        _host.HotkeyPressed += (_, _) => _window.Toggle();
        _host.OpenRequested += (_, _) => _window.ShowLauncher();
        _host.SettingsRequested += (_, _) => OpenSettings();
        _host.QuitRequested += (_, _) => Quit();
        _host.CanResetPosition = () => _settings.LauncherPosition is not null;
        _host.ResetPositionRequested += (_, _) => _window.ResetPosition();

        var hotkey = _settings.Hotkey;
        if (!_host.TryRegisterHotkey(hotkey))
        {
            _host.ShowNotification(
                Loc.Get("Notification_ShortcutUnavailableTitle"),
                Loc.Format("Notification_ShortcutUnavailableMessage", Loc.Shortcut(hotkey)));
        }

        ApplyAppearance();

        _viewModel.Start();

        // A manual start shows the launcher once so the user sees it is running;
        // starting with Windows stays silent in the tray.
        var startedAtSignIn = AppInstance.GetCurrent().GetActivatedEventArgs().Kind == ExtendedActivationKind.StartupTask;
        if (!startedAtSignIn)
        {
            _window.ShowLauncher();
        }
    }

    /// <summary>Called when a second instance was started; it redirected its activation here.</summary>
    internal void OnRedirectedActivation() => _dispatcherQueue?.TryEnqueue(() => _window?.ShowLauncher());

    /// <param name="providerId">The source whose page to show (e.g. to enter its API key); null keeps the current page.</param>
    private void OpenSettings(string? providerId = null)
    {
        if (_settings is null || _host is null)
        {
            return;
        }

        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(new SettingsViewModel(_settings, _host, _providers))
            {
                ResetAndRestart = TryResetAndRestart,
                Restart = Restart,
            };
            _settingsWindow.ApplyAppearance(_settings.ElementTheme, _settings.Backdrop);
            _settingsWindow.Closed += (_, _) =>
            {
                _settingsWindow = null;
                _window?.SetStaysOpen(false);
                _window?.HideIfInactive();
            };
        }

        // The launcher stays open behind the settings window, so changes show up in it right away.
        _window?.SetStaysOpen(true);
        if (providerId is not null)
        {
            _settingsWindow.ShowSource(providerId);
        }

        _settingsWindow.BringToFront();
    }

    private void ApplyAppearance()
    {
        if (_settings is null)
        {
            return;
        }

        _window?.ApplyAppearance(_settings.ElementTheme, _settings.Backdrop);
        _settingsWindow?.ApplyAppearance(_settings.ElementTheme, _settings.Backdrop);
    }

    /// <summary>
    /// Shows Ruedi's texts in <paramref name="language"/>: MRT Core (code and x:Uid) picks its resources from this
    /// override, or from the Windows display language when it's empty. Number and date formats aren't affected; they
    /// keep following the Windows region settings.
    /// </summary>
    private static void ApplyLanguage(AppLanguage language)
    {
        try
        {
            Microsoft.Windows.Globalization.ApplicationLanguages.PrimaryLanguageOverride = AppLanguages.Tag(language);
        }
#pragma warning disable CA1031 // A language that can't be applied must not stop Ruedi; it shows the Windows language.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"Couldn't apply the language {language}: {ex.Message}");
        }
    }

    /// <summary>
    /// Writes default settings and restarts Ruedi, so every setting and every in-memory cache (icons, app and bookmark
    /// lists, web suggestions, translations) starts from scratch; <paramref name="removeSecrets"/> also removes the API
    /// keys. Doesn't return when it works; false when the settings file couldn't be written, and Ruedi keeps running
    /// as it was.
    /// </summary>
    private bool TryResetAndRestart(bool removeSecrets)
    {
        if (_settings is null || !_settings.TryResetToDefaults(removeSecrets))
        {
            return false;
        }

        Restart();
        return true;
    }

    /// <summary>
    /// Starts a new instance of Ruedi and ends this one, so it starts with the saved settings (e.g. a new language).
    /// If the restart fails, Ruedi quits: the next start picks up the saved settings.
    /// </summary>
    private void Restart()
    {
        // Release the tray icon, hotkey and the single-instance key first, so the new process can take them over.
        _settingsWindow?.Close();
        Dispose();
        AppInstance.GetCurrent().UnregisterKey();
        var failure = AppInstance.Restart(string.Empty);

        // Only reached when the restart failed. The settings are already on disk, and this instance no longer has its
        // hotkey or tray icon: quit, so the next start picks them up.
        System.Diagnostics.Debug.WriteLine($"Restart failed: {failure}");
        _window?.Close();
        Exit();
    }

    private void Quit()
    {
        _settingsWindow?.Close();
        Dispose();
        _window?.Close();
        Exit();
    }

    /// <summary>Releases the tray icon, the global hotkey and the providers (file/package watchers).</summary>
    public void Dispose()
    {
        _host?.Dispose();
        _host = null;
        _viewModel?.Dispose();
        foreach (var provider in _providers.OfType<IDisposable>())
        {
            provider.Dispose();
        }

        _providers = [];
        GC.SuppressFinalize(this);
    }

    private static string GetSettingsPath()
    {
        try
        {
            // Packaged: per-package local app data.
            return Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path, "settings.json");
        }
        catch (InvalidOperationException)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ruedi", "settings.json");
        }
    }
}
