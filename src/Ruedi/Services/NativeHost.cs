using Ruedi.Core.Hotkeys;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Ruedi.Services;

/// <summary>
/// A hidden Win32 window owned by the UI thread that receives the global hotkey (WM_HOTKEY)
/// and hosts the notification-area (tray) icon with its context menu.
/// </summary>
internal sealed unsafe class NativeHost : IDisposable
{
    private const string ClassName = "Ruedi.NativeHost";
    private const uint TrayCallbackMessage = PInvoke.WM_APP + 1;
    private const int HotkeyId = 1;
    private const int ProbeHotkeyId = 2;
    private const uint TrayIconId = 1;
    private const uint MenuOpen = 1;
    private const uint MenuQuit = 2;
    private const uint MenuSettings = 3;
    private const uint MenuResetPosition = 4;

    // Win32 menu / tray constants not surfaced as enums by CsWin32.
    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint TPM_BOTTOMALIGN = 0x0020;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint NIN_KEYSELECT = PInvoke.NIN_SELECT | 0x1;

    private readonly WNDPROC _wndProc; // kept alive for the lifetime of the window
    private readonly HWND _hwnd;
    private readonly uint _taskbarCreatedMessage;
    private readonly string _lightTaskbarIconPath;
    private readonly string _darkTaskbarIconPath;
    private HICON _icon;
    private bool _iconForLightTaskbar;
    private string _tooltip;
    private string _openMenuText;
    private bool _hotkeyRegistered;
    private HotkeyGesture? _hotkey;
    private bool _disposed;

    public event EventHandler? HotkeyPressed;
    public event EventHandler? OpenRequested;
    public event EventHandler? QuitRequested;
    public event EventHandler? SettingsRequested;
    public event EventHandler? ResetPositionRequested;

    /// <summary>Whether the launcher was moved; "Reset window position" is grayed out otherwise.</summary>
    public Func<bool>? CanResetPosition { get; set; }

    /// <param name="lightTaskbarIconPath">Tray icon while the taskbar is light (Windows mode "Light").</param>
    /// <param name="darkTaskbarIconPath">Tray icon while the taskbar is dark.</param>
    public NativeHost(string lightTaskbarIconPath, string darkTaskbarIconPath)
    {
        _lightTaskbarIconPath = lightTaskbarIconPath;
        _darkTaskbarIconPath = darkTaskbarIconPath;
        _tooltip = "Ruedi";
        _openMenuText = Loc.Get("Tray_Open");

        _wndProc = WndProc;
        var hInstance = (HINSTANCE)PInvoke.GetModuleHandle((PCWSTR)null).Value;
        fixed (char* className = ClassName)
        fixed (char* windowName = "Ruedi")
        {
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = _wndProc,
                hInstance = hInstance,
                lpszClassName = className,
            };
            PInvoke.RegisterClassEx(in wc);

            // A regular (never shown) top-level window rather than HWND_MESSAGE: tray menus
            // require a window that can become foreground to dismiss correctly.
            _hwnd = PInvoke.CreateWindowEx(0, className, windowName, WINDOW_STYLE.WS_POPUP, 0, 0, 0, 0, HWND.Null, default, hInstance, null);
        }

        _taskbarCreatedMessage = PInvoke.RegisterWindowMessage("TaskbarCreated");
        AddTrayIcon();
    }

    /// <summary>The active hotkey, or null when none could be registered.</summary>
    public HotkeyGesture? ActiveHotkey => _hotkeyRegistered ? _hotkey : null;

    /// <summary>Registers <paramref name="gesture"/> as the global hotkey, replacing the previous one.</summary>
    public bool TryRegisterHotkey(HotkeyGesture gesture)
    {
        SuspendHotkey();
        _hotkey = gesture;
        _hotkeyRegistered = Register(HotkeyId, gesture);
        UpdateTexts();
        return _hotkeyRegistered;
    }

    /// <summary>Temporarily releases the hotkey, e.g. while the user records a new one.</summary>
    public void SuspendHotkey()
    {
        if (_hotkeyRegistered)
        {
            PInvoke.UnregisterHotKey(_hwnd, HotkeyId);
            _hotkeyRegistered = false;
        }
    }

    /// <summary>Re-registers the last hotkey after <see cref="SuspendHotkey"/>.</summary>
    public bool ResumeHotkey() => _hotkey is { } gesture && TryRegisterHotkey(gesture);

    /// <summary>Checks whether another app already owns <paramref name="gesture"/> by briefly registering it.</summary>
    public bool IsHotkeyAvailable(HotkeyGesture gesture)
    {
        if (_hotkeyRegistered && _hotkey == gesture)
        {
            return true;
        }

        if (!Register(ProbeHotkeyId, gesture))
        {
            return false;
        }

        PInvoke.UnregisterHotKey(_hwnd, ProbeHotkeyId);
        return true;
    }

    private bool Register(int id, HotkeyGesture gesture) =>
        PInvoke.RegisterHotKey(_hwnd, id, (HOT_KEY_MODIFIERS)gesture.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT, gesture.VirtualKey);

    private void UpdateTexts()
    {
        UpdateTexts(
            ActiveHotkey is { } active ? Loc.Format("Tray_TooltipWithShortcut", Loc.Shortcut(active)) : Loc.Get("Tray_TooltipNoShortcut"),
            ActiveHotkey is { } hotkey ? $"{Loc.Get("Tray_Open")}\t{Loc.Shortcut(hotkey)}" : Loc.Get("Tray_Open"));
    }

    private void UpdateTexts(string tooltip, string openMenuText)
    {
        _tooltip = tooltip;
        _openMenuText = openMenuText;
        var data = CreateIconData(NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in data);
    }

    /// <summary>Shows a notification balloon/toast originating from the tray icon.</summary>
    public void ShowNotification(string title, string message)
    {
        var data = CreateIconData(NOTIFY_ICON_DATA_FLAGS.NIF_INFO);
        data.szInfoTitle = title;
        data.szInfo = message;
        data.dwInfoFlags = NOTIFY_ICON_INFOTIP_FLAGS.NIIF_WARNING;
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in data);
    }

    private void AddTrayIcon()
    {
        if (_icon.IsNull || _iconForLightTaskbar != TaskbarIsLight())
        {
            LoadIcon();
        }

        var data = CreateIconData(
            NOTIFY_ICON_DATA_FLAGS.NIF_MESSAGE | NOTIFY_ICON_DATA_FLAGS.NIF_ICON |
            NOTIFY_ICON_DATA_FLAGS.NIF_TIP | NOTIFY_ICON_DATA_FLAGS.NIF_SHOWTIP);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_ADD, in data);

        data.Anonymous.uVersion = PInvoke.NOTIFYICON_VERSION_4;
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_SETVERSION, in data);
    }

    /// <summary>Swaps the tray icon when the taskbar switched between light and dark.</summary>
    private void UpdateIconForTheme()
    {
        if (_iconForLightTaskbar == TaskbarIsLight())
        {
            return;
        }

        LoadIcon();
        var data = CreateIconData(NOTIFY_ICON_DATA_FLAGS.NIF_ICON);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_MODIFY, in data);
    }

    /// <summary>Loads the icon for the current taskbar theme, replacing (and freeing) the previous one.</summary>
    private void LoadIcon()
    {
        _iconForLightTaskbar = TaskbarIsLight();
        var size = PInvoke.GetSystemMetrics(SYSTEM_METRICS_INDEX.SM_CXSMICON);
        HICON icon;
        fixed (char* path = _iconForLightTaskbar ? _lightTaskbarIconPath : _darkTaskbarIconPath)
        {
            icon = (HICON)PInvoke.LoadImage(HINSTANCE.Null, path, GDI_IMAGE_TYPE.IMAGE_ICON, size, size, IMAGE_FLAGS.LR_LOADFROMFILE).Value;
        }

        if (!_icon.IsNull)
        {
            PInvoke.DestroyIcon(_icon);
        }

        _icon = icon;
    }

    /// <summary>
    /// Whether the taskbar is light. It follows Windows mode ("SystemUsesLightTheme"), not app mode; the value is
    /// missing before Windows 10 1903 and on some setups, where the taskbar is dark.
    /// </summary>
    private static bool TaskbarIsLight() =>
        Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme",
            0) is 1;

    private NOTIFYICONDATAW CreateIconData(NOTIFY_ICON_DATA_FLAGS flags)
    {
        var data = new NOTIFYICONDATAW
        {
            cbSize = (uint)sizeof(NOTIFYICONDATAW),
            hWnd = _hwnd,
            uID = TrayIconId,
            uFlags = flags,
            uCallbackMessage = TrayCallbackMessage,
            hIcon = _icon,
        };
        data.szTip = _tooltip;
        return data;
    }

    private void ShowContextMenu(int x, int y)
    {
        var menu = PInvoke.CreatePopupMenu();
        try
        {
            AppendMenuItem(menu, MenuOpen, _openMenuText);
            AppendMenuItem(menu, MenuSettings, Loc.Get("Tray_Settings"));
            AppendMenuItem(menu, MenuResetPosition, Loc.Get("Tray_ResetPosition"), enabled: CanResetPosition?.Invoke() == true);
            PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, default(PCWSTR));
            AppendMenuItem(menu, MenuQuit, Loc.Get("Tray_Quit"));

            PInvoke.SetForegroundWindow(_hwnd);
            var command = PInvoke.TrackPopupMenuEx(
                menu,
                TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN,
                x,
                y,
                _hwnd,
                null);
            PInvoke.PostMessage(_hwnd, PInvoke.WM_NULL, default, default);

            switch ((uint)command.Value)
            {
                case MenuOpen:
                    OpenRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case MenuSettings:
                    SettingsRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case MenuResetPosition:
                    ResetPositionRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case MenuQuit:
                    QuitRequested?.Invoke(this, EventArgs.Empty);
                    break;
                default:
                    break; // Dismissed, or a separator.
            }
        }
        finally
        {
            PInvoke.DestroyMenu(menu);
        }
    }

    private static void AppendMenuItem(HMENU menu, uint id, string text, bool enabled = true)
    {
        fixed (char* p = text)
        {
            var flags = enabled ? MENU_ITEM_FLAGS.MF_STRING : MENU_ITEM_FLAGS.MF_STRING | MENU_ITEM_FLAGS.MF_GRAYED;
            PInvoke.AppendMenu(menu, flags, id, p);
        }
    }

    private LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        try
        {
            return HandleMessage(hwnd, msg, wParam, lParam);
        }
#pragma warning disable CA1031 // Exceptions must never cross the native window-procedure boundary.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Exceptions must never cross the native boundary.
            System.Diagnostics.Debug.WriteLine(ex);
            return (LRESULT)0;
        }
    }

    private LRESULT HandleMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (msg == PInvoke.WM_HOTKEY && (int)wParam.Value == HotkeyId)
        {
            HotkeyPressed?.Invoke(this, EventArgs.Empty);
            return (LRESULT)0;
        }

        if (msg == TrayCallbackMessage)
        {
            // NOTIFYICON_VERSION_4: LOWORD(lParam) = event, wParam = anchor x/y.
            var trayEvent = (uint)(lParam.Value & 0xFFFF);
            switch (trayEvent)
            {
                case PInvoke.NIN_SELECT:
                case NIN_KEYSELECT:
                    OpenRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case PInvoke.WM_CONTEXTMENU:
                    var x = (short)(wParam.Value & 0xFFFF);
                    var y = (short)((wParam.Value >> 16) & 0xFFFF);
                    ShowContextMenu(x, y);
                    break;
                default:
                    break; // Every other tray notification (hover, balloons) needs nothing.
            }

            return (LRESULT)0;
        }

        if (msg == _taskbarCreatedMessage && _taskbarCreatedMessage != 0)
        {
            // Explorer restarted: the tray icon has to be added again.
            AddTrayIcon();
            return (LRESULT)0;
        }

        if (msg == PInvoke.WM_SETTINGCHANGE && lParam.Value != 0 &&
            new string((char*)lParam.Value) == "ImmersiveColorSet")
        {
            // Light/dark mode changed (also sent for accent color changes, hence the check inside).
            UpdateIconForTheme();
        }

        return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_hotkeyRegistered)
        {
            PInvoke.UnregisterHotKey(_hwnd, HotkeyId);
        }

        var data = CreateIconData(0);
        PInvoke.Shell_NotifyIcon(NOTIFY_ICON_MESSAGE.NIM_DELETE, in data);

        if (!_icon.IsNull)
        {
            PInvoke.DestroyIcon(_icon);
        }

        PInvoke.DestroyWindow(_hwnd);
    }
}
