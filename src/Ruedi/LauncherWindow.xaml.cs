using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Input;
using Ruedi.Core.Settings;
using Ruedi.Services;
using Ruedi.ViewModels;
using Windows.Graphics;
using Windows.System;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace Ruedi;

/// <summary>
/// The floating launcher: a borderless, always-on-top acrylic window that is hidden instead of closed,
/// never shows up in the taskbar or Alt+Tab and keeps keyboard focus in the search box.
/// </summary>
public sealed partial class LauncherWindow : Window
{
    private const int LogicalWidth = 720;
    private const int LogicalHeight = 480;

    // The search bar's height until it has been laid out (its padding and the 20px text box).
    private const int FallbackHeaderHeight = 64;

    // The expanded window's height in physical pixels on the monitor it opened on, and that monitor's scale.
    private int _expandedHeight;
    private double _scale = 1.0;

    private readonly HWND _hwnd;
    private bool _staysOpen;

    // The question asked before an action runs (ActionPolicy.NeedsConfirmation), while it is open.
    private ContentDialog? _confirmation;

    // While the header or footer is dragged: where the cursor and the window were when it started.
    private (System.Drawing.Point Cursor, PointInt32 Window)? _drag;

    public LauncherWindow(LauncherViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();

        _hwnd = (HWND)Win32Interop.GetWindowFromWindowId(AppWindow.Id);

        AppWindow.Title = "Ruedi";
        AppWindow.IsShownInSwitchers = false;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            // Keep the Windows 11 border, rounded corners and shadow, drop the caption.
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
        }

        AppWindow.Closing += (_, e) =>
        {
            // Alt+F4 hides the launcher; quitting is done from the tray icon.
            e.Cancel = true;
            HideLauncher();
        };

        Activated += OnActivated;

        // Results are shown flat, or in "Favorites" / "All" sections when favorites are among them.
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LauncherViewModel.Results))
            {
                UpdateResultsSource();
            }
            else if (e.PropertyName == nameof(LauncherViewModel.IsCollapsed))
            {
                ApplyHeight();
            }
        };
        UpdateResultsSource();

        // The search bar is the collapsed window's height: once it is laid out (or changes, in a scope), fit to it.
        SearchHeader.SizeChanged += (_, _) =>
        {
            if (ViewModel.IsCollapsed)
            {
                ApplyHeight();
            }
        };

        // The panel's elevation shadow falls onto the results list behind it. Receivers can only be added
        // once both elements are in the live tree; doing it in the constructor fails fast inside XAML.
        Root.Loaded += (_, _) =>
        {
            ActionPanelShadow.Receivers.Add(ResultsList);

            // The first ShowLauncher (at app start) runs before the content is loaded, so its focus call does
            // nothing; focus the search box once the content is there. Deferred so it lands after layout settles.
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (AppWindow.IsVisible)
                {
                    FocusSearch();
                }
            });
        };

        // No title bar: dragging the search field (around the text box) or the footer moves the window.
        foreach (var handle in new UIElement[] { SearchHeader, Footer })
        {
            handle.PointerPressed += DragHandle_PointerPressed;
            handle.PointerMoved += DragHandle_PointerMoved;
            handle.PointerReleased += DragHandle_PointerReleased;
            handle.PointerCaptureLost += (_, _) => EndDrag();
        }
    }

    public LauncherViewModel ViewModel { get; }

    /// <summary>Raised when the user presses Ctrl+, in the launcher.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>A result asked for its source's settings page (its API key is missing, say); the argument is the source's ID.</summary>
    public event EventHandler<string>? SourceSettingsRequested;

    public void ApplyAppearance(ElementTheme theme, WindowBackdrop backdrop)
    {
        Root.RequestedTheme = theme;
        Backdrops.Apply(this, backdrop, SolidBackground);
    }

    public bool IsLauncherVisible => AppWindow.IsVisible;

    /// <summary>
    /// While the settings window is open, the launcher stays open when it loses focus, so changes (like the result
    /// size) can be seen in it, and it isn't always on top, so it doesn't cover the settings window.
    /// </summary>
    public void SetStaysOpen(bool staysOpen)
    {
        _staysOpen = staysOpen;
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop = !staysOpen;
        }
    }

    /// <summary>
    /// Forgets where the user dragged the launcher to (tray menu → "Reset window position") and shows it in its usual
    /// spot, so the user sees where it went.
    /// </summary>
    public void ResetPosition()
    {
        ViewModel.ForgetPosition();
        ShowLauncher();
    }

    /// <summary>Hides the launcher unless it's the active window, e.g. once the settings window is closed.</summary>
    public void HideIfInactive()
    {
        if (AppWindow.IsVisible && PInvoke.GetForegroundWindow() != _hwnd)
        {
            HideLauncher();
        }
    }

    public void Toggle()
    {
        if (AppWindow.IsVisible && PInvoke.GetForegroundWindow() == _hwnd)
        {
            HideLauncher();
        }
        else
        {
            ShowLauncher();
        }
    }

    public void ShowLauncher()
    {
        PositionOnActiveMonitor();
        AppWindow.Show(activateWindow: true);
        Activate();
        PInvoke.SetForegroundWindow(_hwnd);
        FocusSearch();
    }

    public void HideLauncher()
    {
        // A pending question is answered with "no": the action doesn't run behind the user's back later.
        _confirmation?.Hide();
        CloseActionPanel(focusSearch: false);
        if (AppWindow.IsVisible)
        {
            AppWindow.Hide();
        }

        // The launcher always opens in the main search, as it was before a scope was entered, and collapsed again
        // if that is the layout (while hidden, so it doesn't visibly shrink first).
        ViewModel.LeaveScope();
        ViewModel.ResetExpansion();
    }

    /// <summary>The scope's option was picked (or the drop-down closed): back to typing.</summary>
    private void ScopeChoiceBox_DropDownClosed(object? sender, object e) => TypingBox.Focus(FocusState.Programmatic);

    /// <summary>Opens the drop-down of the scope's option at <paramref name="index"/> (Ctrl+L, Ctrl+Shift+L).</summary>
    private void OpenScopeChoice(int index)
    {
        if (index >= 0 && ScopeChoiceList.ContainerFromIndex(index) is DependencyObject container
            && FindDescendant<ComboBox>(container) is { } box)
        {
            box.Focus(FocusState.Keyboard);
            box.IsDropDownOpen = true;
        }
    }

    private static T? FindDescendant<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? FindDescendant<T>(child)) is { } match)
            {
                return match;
            }
        }

        return null;
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        ViewModel.LeaveScope();
        FocusSearch();
    }

    private void FocusSearch()
    {
        TypingBox.Focus(FocusState.Programmatic);
        if (!ViewModel.IsEditorLayout)
        {
            // Keep the last query but select it, so typing replaces it immediately.
            SearchBox.SelectAll();
        }

        ViewModel.SelectFirst();
    }

    /// <summary>Where the user types: the header's search line, or the text editor layout's input box.</summary>
    private TextBox TypingBox => ViewModel.IsEditorLayout ? EditorInput : SearchBox;

    /// <summary>
    /// A key in the text editor layout's input or output box (<see cref="LauncherKeyMap.ForEditor"/>): Enter and Tab
    /// stay with the text box; Ctrl+Enter runs the shown result's main action.
    /// </summary>
    private void Editor_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var result = ViewModel.EditorResult;
        var command = LauncherKeyMap.ForEditor(
            PressedGesture(e.Key), result is null ? null : ViewModel.ActionsFor(result), ViewModel.ScopeChoiceCount);
        e.Handled = command.IsHandled;

        switch (command.Kind)
        {
            case LauncherCommandKind.LeaveScope:
                ViewModel.LeaveScope();
                FocusSearch();
                break;
            case LauncherCommandKind.OpenActionPanel:
                ViewModel.SelectFirst();
                OpenActionPanel();
                break;
            case LauncherCommandKind.OpenScopeChoice:
                OpenScopeChoice(ViewModel.MainChoiceIndex);
                break;
            case LauncherCommandKind.OpenOtherScopeChoice:
                OpenScopeChoice(ViewModel.OtherChoiceIndex);
                break;
            case LauncherCommandKind.RunAction:
                if (command.Action is { } action && result is not null)
                {
                    StartAction(action, result);
                }

                break;
            case LauncherCommandKind.NotHandled:
            case LauncherCommandKind.Swallow:
            case LauncherCommandKind.MoveSelection:
            case LauncherCommandKind.CloseActionPanel:
            case LauncherCommandKind.HideLauncher:
            case LauncherCommandKind.OpenSettings:
            case LauncherCommandKind.UndoHide:
            case LauncherCommandKind.Expand:
                break; // The editor's key map never returns these.
            default:
                break;
        }
    }

    /// <summary>The notice bar's button: the notice's main action (e.g. open the settings to enter an API key).</summary>
    private void NoticeAction_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.EditorResult is { } notice && ViewModel.ActionsFor(notice) is [var primary, ..])
        {
            StartAction(primary, notice);
        }
    }

    /// <summary>
    /// Opens on the monitor that contains the mouse cursor: where the user dragged the launcher to if that is on this
    /// monitor, else centered horizontally in its upper part (<see cref="LauncherPlacement"/>). Placed by its expanded
    /// size even while collapsed, so growing downward never takes it past the bottom of the screen.
    /// </summary>
    private void PositionOnActiveMonitor()
    {
        PInvoke.GetCursorPos(out var cursor);
        var area = DisplayArea.GetFromPoint(new PointInt32(cursor.X, cursor.Y), DisplayAreaFallback.Nearest);
        var work = area.WorkArea;

        _scale = GetMonitorScale(cursor);
        var width = Math.Min((int)Math.Round(LogicalWidth * _scale), work.Width);
        _expandedHeight = Math.Min((int)Math.Round(LogicalHeight * _scale), work.Height);
        var (x, y) = LauncherPlacement.Place(
            new PixelRect(work.X, work.Y, work.Width, work.Height), width, _expandedHeight, ViewModel.MovedPosition);

        AppWindow.MoveAndResize(new RectInt32(x, y, width, CurrentHeight()));

        ViewModel.IconPixelSize = (int)Math.Ceiling(ResultMetrics.LargestIconSize * _scale);
    }

    /// <summary>Collapses the window to its search bar or expands it again, keeping its top edge in place.</summary>
    private void ApplyHeight()
    {
        if (_expandedHeight == 0)
        {
            return; // Not placed yet: the first ShowLauncher sizes it.
        }

        var height = CurrentHeight();
        if (AppWindow.Size.Height != height)
        {
            AppWindow.Resize(new SizeInt32(AppWindow.Size.Width, height));
        }
    }

    /// <summary>
    /// The window's height in physical pixels: expanded, or just the search bar plus the window's border (the
    /// difference between its outer and its client size).
    /// </summary>
    private int CurrentHeight()
    {
        if (!ViewModel.IsCollapsed)
        {
            return _expandedHeight;
        }

        var header = SearchHeader.ActualHeight > 0 ? SearchHeader.ActualHeight : FallbackHeaderHeight;
        var border = Math.Max(0, AppWindow.Size.Height - AppWindow.ClientSize.Height);
        return Math.Min((int)Math.Ceiling(header * _scale) + border, _expandedHeight);
    }



    // ----- Moving the window by dragging -----
    // The text box handles its own presses, so pressing it types instead of dragging. Positions are in screen pixels
    // (the cursor's, not the pointer's in the window, which moves along with the window).

    private void DragHandle_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!e.GetCurrentPoint(Root).Properties.IsLeftButtonPressed || !PInvoke.GetCursorPos(out var cursor))
        {
            return;
        }

        _drag = (cursor, AppWindow.Position);
        ((UIElement)sender).CapturePointer(e.Pointer);
        e.Handled = true;
    }

    private void DragHandle_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_drag is { } drag && PInvoke.GetCursorPos(out var cursor))
        {
            AppWindow.Move(new PointInt32(drag.Window.X + cursor.X - drag.Cursor.X, drag.Window.Y + cursor.Y - drag.Cursor.Y));
        }
    }

    private void DragHandle_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        ((UIElement)sender).ReleasePointerCapture(e.Pointer);
        EndDrag();
        TypingBox.Focus(FocusState.Programmatic);
    }

    /// <summary>Ends a drag; a window that moved opens at its new position next time.</summary>
    private void EndDrag()
    {
        if (_drag is not { } drag)
        {
            return;
        }

        _drag = null;
        var position = AppWindow.Position;
        if (position.X != drag.Window.X || position.Y != drag.Window.Y)
        {
            ViewModel.RememberPosition(position.X, position.Y);
        }
    }

    internal static double GetMonitorScale(System.Drawing.Point point)
    {
        var monitor = PInvoke.MonitorFromPoint(point, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        return PInvoke.GetDpiForMonitor(monitor, MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out _).Succeeded
            ? dpiX / 96.0
            : 1.0;
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState == WindowActivationState.Deactivated)
        {
            // Like Start and other flyouts: clicking elsewhere dismisses the launcher, unless settings are open.
            if (!_staysOpen)
            {
                HideLauncher();
            }
        }
        else if (ViewModel.IsActionPanelOpen)
        {
            ActionSearchBox.Focus(FocusState.Programmatic);
        }
        else
        {
            TypingBox.Focus(FocusState.Programmatic);
        }
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var selected = ViewModel.SelectedItem;
        var command = LauncherKeyMap.ForSearchBox(
            PressedGesture(e.Key),
            () => selected is null ? null : ViewModel.ActionsFor(selected),
            new SearchBoxState(ViewModel.IsInScope, ViewModel.Query.Length == 0, ViewModel.CanUndoHide, ViewModel.ScopeChoiceCount, ViewModel.IsCollapsed));
        e.Handled = command.IsHandled;

        switch (command.Kind)
        {
            case LauncherCommandKind.Expand:
                ViewModel.Expand();
                break;
            case LauncherCommandKind.OpenScopeChoice:
                OpenScopeChoice(ViewModel.MainChoiceIndex);
                break;
            case LauncherCommandKind.OpenOtherScopeChoice:
                OpenScopeChoice(ViewModel.OtherChoiceIndex);
                break;
            case LauncherCommandKind.LeaveScope:
                ViewModel.LeaveScope();
                FocusSearch();
                break;
            case LauncherCommandKind.UndoHide:
                ViewModel.UndoHide();
                break;
            case LauncherCommandKind.MoveSelection:
                ViewModel.MoveSelection(command.Delta);
                break;
            case LauncherCommandKind.OpenActionPanel:
                OpenActionPanel();
                break;
            case LauncherCommandKind.RunAction:
                if (command.Action is { } action && selected is not null)
                {
                    StartAction(action, selected);
                }

                break;
            case LauncherCommandKind.HideLauncher:
                HideLauncher();
                break;
            case LauncherCommandKind.OpenSettings:
                // The launcher stays open behind the settings window (SetStaysOpen).
                CloseActionPanel(focusSearch: false);
                SettingsRequested?.Invoke(this, EventArgs.Empty);
                break;
            case LauncherCommandKind.NotHandled:
            case LauncherCommandKind.Swallow:
            case LauncherCommandKind.CloseActionPanel:
                break; // Nothing to do (the search box's key map never closes the panel).
            default:
                break;
        }
    }

    private static bool IsKeyDown(VirtualKey key) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(key)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    /// <summary>The key just pressed together with the modifiers currently held.</summary>
    private static HotkeyGesture PressedGesture(VirtualKey key)
    {
        var modifiers = HotkeyModifiers.None;
        if (IsKeyDown(VirtualKey.Control))
        {
            modifiers |= HotkeyModifiers.Control;
        }
        if (IsKeyDown(VirtualKey.Shift))
        {
            modifiers |= HotkeyModifiers.Shift;
        }
        if (IsKeyDown(VirtualKey.Menu))
        {
            modifiers |= HotkeyModifiers.Alt;
        }
        if (IsKeyDown(VirtualKey.LeftWindows) || IsKeyDown(VirtualKey.RightWindows))
        {
            modifiers |= HotkeyModifiers.Win;
        }
        return new HotkeyGesture(modifiers, (uint)key);
    }



    // ----- Action panel -----

    private void OpenActionPanel()
    {
        if (ViewModel.OpenActionPanel())
        {
            ActionSearchBox.Focus(FocusState.Programmatic);
        }
    }

    private void CloseActionPanel(bool focusSearch)
    {
        if (!ViewModel.IsActionPanelOpen)
        {
            return;
        }

        ViewModel.CloseActionPanel();
        if (focusSearch)
        {
            TypingBox.Focus(FocusState.Programmatic);
        }
    }

    private void ActionSearchBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var target = ViewModel.ActionTarget;
        var command = LauncherKeyMap.ForActionPanel(
            PressedGesture(e.Key),
            target is null ? null : ViewModel.ActionsFor(target),
            ViewModel.SelectedAction?.Action);
        e.Handled = command.IsHandled;

        switch (command.Kind)
        {
            case LauncherCommandKind.MoveSelection:
                ViewModel.MoveActionSelection(command.Delta);
                break;
            case LauncherCommandKind.CloseActionPanel:
                CloseActionPanel(focusSearch: true);
                break;
            case LauncherCommandKind.RunAction:
                if (command.Action is { } action && target is not null)
                {
                    StartAction(action, target);
                }

                break;
            case LauncherCommandKind.NotHandled:
            case LauncherCommandKind.Swallow:
            case LauncherCommandKind.OpenActionPanel:
            case LauncherCommandKind.HideLauncher:
            case LauncherCommandKind.OpenSettings:
            case LauncherCommandKind.UndoHide:
            case LauncherCommandKind.LeaveScope:
            case LauncherCommandKind.OpenScopeChoice:
            case LauncherCommandKind.OpenOtherScopeChoice:
            case LauncherCommandKind.Expand:
                break; // The action panel's key map never returns these.
            default:
                break;
        }
    }

    private void ActionsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is ActionItem action && ViewModel.ActionTarget is { } target)
        {
            StartAction(action.Action, target);
        }
    }

    private void ActionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ActionsList.SelectedItem is { } item)
        {
            ActionsList.ScrollIntoView(item);
        }
    }

    /// <summary>Right-click a result: select it and show its actions (the Windows context-menu gesture).</summary>
    private void ResultsList_RightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ResultItem item)
        {
            var index = ViewModel.Results.ToList().IndexOf(item);
            if (index >= 0)
            {
                ViewModel.SelectedIndex = index;
                OpenActionPanel();
                e.Handled = true;
            }
        }
    }

    /// <summary>
    /// Starts <see cref="RunActionAsync"/> from a key or click handler. Provider actions already report their own
    /// failures (<see cref="ActionPolicy.RunGuardedAsync"/>); this catches what's left (e.g. asking for confirmation),
    /// so no failure goes unnoticed or ends the process.
    /// </summary>
    private async void StartAction(ResultAction action, ResultItem item)
    {
        try
        {
            await RunActionAsync(action, item);
        }
#pragma warning disable CA1031 // Fire-and-forget from UI handlers: report the failure instead of crashing.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine(ex);
            try
            {
                ShowFeedback(ActionPolicy.FeedbackFor(ActionOutcome.Failed));
            }
#pragma warning disable CA1031 // Last resort inside an async void handler: nothing may escape.
            catch (Exception feedbackError)
#pragma warning restore CA1031
            {
                System.Diagnostics.Debug.WriteLine(feedbackError);
            }
        }
    }

    private void ShowFeedback(ActionFeedback feedback)
    {
        if (feedback.ShowLauncher)
        {
            ShowLauncher();
        }

        if (feedback.StatusKey is { } statusKey)
        {
            ViewModel.ShowTransientStatus(Loc.Get(statusKey), feedback.IsFailure);
        }
    }

    /// <summary>Runs an action on <paramref name="item"/>; the launcher's behavior around it comes from <see cref="ActionPolicy"/>.</summary>
    private async Task RunActionAsync(ResultAction action, ResultItem item)
    {
        CloseActionPanel(focusSearch: true);

        if (ActionPolicy.IsFavoriteToggle(action))
        {
            var isFavorite = ViewModel.ToggleFavorite(item);
            ViewModel.ShowTransientStatus(Loc.Get(ActionPolicy.FavoriteStatusKey(isFavorite)));
            return;
        }

        if (action == LauncherActions.Hide)
        {
            ViewModel.Hide(item);
            return;
        }

        if (action == LauncherActions.OpenSourceSettings)
        {
            // The launcher stays open behind the settings window, like with Ctrl+,.
            SourceSettingsRequested?.Invoke(this, item.Result.ProviderId);
            return;
        }

        if (action == LauncherActions.EnterScope)
        {
            ViewModel.EnterScope(item);
            TypingBox.Focus(FocusState.Programmatic);
            return;
        }

        if (ActionPolicy.NeedsConfirmation(action) && !await ConfirmAsync(action, item))
        {
            TypingBox.Focus(FocusState.Programmatic);
            return;
        }

        if (ActionPolicy.HidesLauncherFirst(action))
        {
            HideLauncher();
        }

        ShowFeedback(ActionPolicy.FeedbackFor(await ViewModel.RunProviderActionAsync(item, action)));
    }

    /// <summary>
    /// Asks the action's question in a dialog over the launcher: the action's title confirms (Enter), Cancel (Esc)
    /// doesn't. False when declined, when the launcher hides meanwhile, or when a question is already open.
    /// </summary>
    private async Task<bool> ConfirmAsync(ResultAction action, ResultItem item)
    {
        if (_confirmation is not null)
        {
            return false;
        }

        var confirmation = ViewModel.ConfirmationOf(item, action);
        _confirmation = new ContentDialog
        {
            XamlRoot = Root.XamlRoot,
            RequestedTheme = Root.ActualTheme,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = confirmation.Question,
            Content = confirmation.Details is { } details ? new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap } : null,
            PrimaryButtonText = ViewModel.TitleOf(item, action),
            CloseButtonText = Loc.Get("Confirmation_Cancel"),
            DefaultButton = ContentDialogButton.Primary,
        };
        try
        {
            return await _confirmation.ShowAsync() == ContentDialogResult.Primary;
        }
        finally
        {
            _confirmation = null;
        }
    }

    private void ResultsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        // A click outside the open panel dismisses it (like any flyout) instead of launching.
        if (ViewModel.IsActionPanelOpen)
        {
            CloseActionPanel(focusSearch: true);
            return;
        }

        RunPrimaryAction(e.ClickedItem as ResultItem);
    }

    /// <summary>
    /// Selection stays index-based on the flat <see cref="LauncherViewModel.Results"/>: a grouped ListView
    /// indexes its items across groups in the same order, and section headers are not items.
    /// </summary>
    private void UpdateResultsSource()
    {
        var source = (Microsoft.UI.Xaml.Data.CollectionViewSource)Root.Resources["ResultsSource"];
        source.Source = ViewModel.ResultSections;
        ResultsList.ItemsSource = source.View;
    }

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsList.SelectedIndex == 0)
        {
            // The top result: show the list from its very top, with its section header and padding. ScrollIntoView
            // would only make the row visible, and while the list is still at the collapsed window's size (it is
            // just expanding) the row doesn't fit, so it scrolled the row under the pinned header and left the list
            // 6px down once the window had grown.
            FindDescendant<ScrollViewer>(ResultsList)?.ChangeView(null, 0, null, disableAnimation: true);
        }
        else if (ResultsList.SelectedItem is { } item)
        {
            ResultsList.ScrollIntoView(item);
        }
    }

    /// <summary>A click runs the primary action, like Enter: same path as the action panel.</summary>
    private void RunPrimaryAction(ResultItem? item)
    {
        if (item is not null && ViewModel.ActionsFor(item) is [var primary, ..])
        {
            StartAction(primary, item);
        }
    }
}
