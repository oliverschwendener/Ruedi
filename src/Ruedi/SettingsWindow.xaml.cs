using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Ruedi.Core.Settings;
using Ruedi.Services;
using Ruedi.ViewModels;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Ruedi;

/// <summary>A regular Windows 11 window (Mica, custom title bar) laid out like the Settings app.</summary>
public sealed partial class SettingsWindow : Window
{
    // Room for the sidebar (260) plus cards wide enough to keep their controls beside the text, and tall enough to
    // show a whole page (e.g. every browser on the Bookmarks page) without scrolling.
    private const int LogicalWidth = 1200;
    private const int LogicalHeight = 860;

    // On smaller screens, leave some of the desktop visible around the window.
    private const double MaxScreenShare = 0.9;

    private readonly HWND _hwnd;
    private bool _dialogOpen;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        _hwnd = (HWND)Win32Interop.GetWindowFromWindowId(AppWindow.Id);

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.SetIcon("Assets/AppIcon.ico");
        AppWindow.Title = Loc.Get("Settings_WindowTitle");

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = 480;
            presenter.PreferredMinimumHeight = 400;
        }

        AddFeaturePages();
        Nav.SelectedItem = GeneralItem;

        CenterOnActiveMonitor();
        _ = ViewModel.LoadAsync();
        Closed += (_, _) => ViewModel.Detach();
    }

    public SettingsViewModel ViewModel { get; }

    /// <summary>
    /// Resets every setting and restarts Ruedi; the argument says whether to remove the API keys too. False when the
    /// settings file couldn't be written.
    /// </summary>
    internal Func<bool, bool>? ResetAndRestart { get; init; }

    /// <summary>Restarts Ruedi with the saved settings, e.g. to show a newly chosen language.</summary>
    internal Action? Restart { get; init; }

    private void RestartForLanguage_Click(object sender, RoutedEventArgs e) => Restart?.Invoke();

    public void ApplyAppearance(ElementTheme theme, WindowBackdrop backdrop)
    {
        Root.RequestedTheme = theme;
        Backdrops.Apply(this, backdrop, SolidBackground);
        AppWindow.TitleBar.PreferredTheme = theme switch
        {
            ElementTheme.Light => TitleBarTheme.Light,
            ElementTheme.Dark => TitleBarTheme.Dark,
            ElementTheme.Default => TitleBarTheme.UseDefaultAppMode,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
        PInvoke.SetForegroundWindow(_hwnd);
    }

    /// <summary>Shows the page of the source <paramref name="providerId"/>, e.g. so the user can enter its API key.</summary>
    public void ShowSource(string providerId)
    {
        if (Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (i.Tag as FeatureSettingsViewModel)?.Id == providerId) is { } item)
        {
            Nav.SelectedItem = item;
        }
    }

    /// <summary>One sidebar entry per search source, in registration order.</summary>
    private void AddFeaturePages()
    {
        foreach (var feature in ViewModel.Features)
        {
            var item = new NavigationViewItem
            {
                Content = feature.Title,
                Icon = new FontIcon { Glyph = feature.Glyph },
                Tag = feature,
            };
            AutomationProperties.SetAutomationId(item, $"Nav_{feature.Id}");
            Nav.MenuItems.Add(item);
        }
    }

    private void Nav_SelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        var feature = (args.SelectedItem as NavigationViewItem)?.Tag as FeatureSettingsViewModel;
        var hidden = ReferenceEquals(args.SelectedItem, HiddenItem);
        ViewModel.SelectedFeature = feature;
        GeneralPage.Visibility = feature is null && !hidden ? Visibility.Visible : Visibility.Collapsed;
        HiddenPage.Visibility = hidden ? Visibility.Visible : Visibility.Collapsed;
        FeaturePage.Visibility = feature is null ? Visibility.Collapsed : Visibility.Visible;
        if (hidden)
        {
            _ = ViewModel.LoadHiddenAsync();
        }
        else
        {
            ViewModel.LeaveHidden();
        }

        PageScroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void CenterOnActiveMonitor()
    {
        PInvoke.GetCursorPos(out var cursor);
        var work = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest).WorkArea;
        var scale = LauncherWindow.GetMonitorScale(cursor);
        var width = Math.Min((int)(LogicalWidth * scale), (int)(work.Width * MaxScreenShare));
        var height = Math.Min((int)(LogicalHeight * scale), (int)(work.Height * MaxScreenShare));
        AppWindow.MoveAndResize(new RectInt32(
            work.X + ((work.Width - width) / 2),
            work.Y + ((work.Height - height) / 2),
            width,
            height));
    }

    private async void EditShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen)
        {
            return;
        }

        _dialogOpen = true;
        try
        {
            using var dialog = new ShortcutDialog(ViewModel, _hwnd)
            {
                XamlRoot = Root.XamlRoot,
                RequestedTheme = Root.ActualTheme,
            };
            await dialog.ShowAsync();
            ViewModel.EndShortcutEdit(dialog.Result);
        }
        catch (COMException)
        {
            // An async void handler: an escaping exception would end the process. Keep the current shortcut.
            ViewModel.EndShortcutEdit(null);
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (_dialogOpen || ResetAndRestart is null)
        {
            return;
        }

        _dialogOpen = true;
        try
        {
            // Off by default: removed keys can't be restored from the backup like the settings file can.
            var removeSecrets = new CheckBox { Content = Loc.Get("ResetDialog_RemoveSecrets") };
            AutomationProperties.SetAutomationId(removeSecrets, "ResetRemoveSecrets");
            var confirm = new ContentDialog
            {
                XamlRoot = Root.XamlRoot,
                RequestedTheme = Root.ActualTheme,
                Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
                Title = Loc.Get("ResetDialog_Title"),
                Content = new StackPanel
                {
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock { Text = Loc.Get("ResetDialog_Message"), TextWrapping = TextWrapping.Wrap },
                        removeSecrets,
                    },
                },
                PrimaryButtonText = Loc.Get("ResetDialog_Confirm"),
                CloseButtonText = Loc.Get("Confirmation_Cancel"),
                DefaultButton = ContentDialogButton.Close,
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary || ResetAndRestart(removeSecrets.IsChecked == true))
            {
                return;
            }

            // Only reached when the settings file couldn't be written; otherwise Ruedi has restarted.
            var failed = new ContentDialog
            {
                XamlRoot = Root.XamlRoot,
                RequestedTheme = Root.ActualTheme,
                Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
                Title = Loc.Get("ResetDialog_FailedTitle"),
                Content = new TextBlock { Text = Loc.Get("ResetDialog_FailedMessage"), TextWrapping = TextWrapping.Wrap },
                CloseButtonText = Loc.Get("ResetDialog_FailedClose"),
            };
            await failed.ShowAsync();
        }
        catch (COMException)
        {
            // An async void handler: an escaping exception would end the process. Nothing was reset.
        }
        finally
        {
            _dialogOpen = false;
        }
    }

    private async void OpenSettingsFolder_Click(object sender, RoutedEventArgs e)
    {
        var folder = Path.GetDirectoryName(ViewModel.SettingsFilePath);
        if (folder is null || !Directory.Exists(folder))
        {
            return;
        }

        try
        {
            await Windows.System.Launcher.LaunchFolderPathAsync(folder);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or ArgumentException)
        {
            // An async void handler: an escaping exception would end the process. Explorer simply doesn't open.
        }
    }
}
