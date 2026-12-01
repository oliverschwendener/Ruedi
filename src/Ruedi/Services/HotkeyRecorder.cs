using System.Runtime.InteropServices;
using Ruedi.Core.Hotkeys;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Ruedi.Services;

/// <summary>
/// Captures a key combination for the shortcut picker. A low-level keyboard hook is used (like PowerToys)
/// because shell and system shortcuts — Alt+Space's window menu, Win+… — never reach a XAML control.
/// Keys are only observed while <paramref name="ownerWindow"/> is the foreground window, and the hook is
/// removed as soon as recording ends. Plain Tab, Enter and Esc pass through so the dialog stays usable.
/// </summary>
internal sealed unsafe class HotkeyRecorder : IDisposable
{
    private const uint VK_TAB = 0x09;
    private const uint VK_RETURN = 0x0D;
    private const uint VK_ESCAPE = 0x1B;

    private readonly HWND _ownerWindow;
    private readonly HOOKPROC _proc; // kept alive while the hook is installed
    private HHOOK _hook;
    private HotkeyModifiers _held;

    public HotkeyRecorder(nint ownerWindow)
    {
        _ownerWindow = (HWND)ownerWindow;
        _proc = HookProc;
    }

    /// <summary>Raised on the UI thread whenever the pressed combination changes.</summary>
    public event EventHandler<HotkeyGesture>? GestureRecorded;

    public void Start()
    {
        if (!_hook.IsNull)
        {
            return;
        }

        _held = HotkeyModifiers.None;
        var module = (HINSTANCE)PInvoke.GetModuleHandle((PCWSTR)null).Value;
        _hook = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, _proc, module, 0);
    }

    public void Stop()
    {
        if (!_hook.IsNull)
        {
            PInvoke.UnhookWindowsHookEx(_hook);
            _hook = default;
        }
    }

    private LRESULT HookProc(int code, WPARAM wParam, LPARAM lParam)
    {
        if (code < 0 || PInvoke.GetForegroundWindow() != _ownerWindow)
        {
            return PInvoke.CallNextHookEx(_hook, code, wParam, lParam);
        }

        var info = (KBDLLHOOKSTRUCT*)lParam.Value;
        var vk = info->vkCode;
        var message = (uint)wParam.Value;
        var isDown = message is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
        var modifier = ModifierFor(vk);

        if (modifier != HotkeyModifiers.None)
        {
            _held = isDown ? _held | modifier : _held & ~modifier;
            if (isDown)
            {
                Raise(new HotkeyGesture(_held, 0));
            }

            // Swallow so a lone Alt doesn't open access keys and a lone Win doesn't open Start.
            return (LRESULT)1;
        }

        if (_held == HotkeyModifiers.None && vk is VK_TAB or VK_RETURN or VK_ESCAPE)
        {
            return PInvoke.CallNextHookEx(_hook, code, wParam, lParam);
        }

        if (isDown)
        {
            Raise(new HotkeyGesture(_held, vk));
        }

        return (LRESULT)1;
    }

    /// <summary>Raises <see cref="GestureRecorded"/> from the native hook: exceptions must never cross that boundary.</summary>
    private void Raise(HotkeyGesture gesture)
    {
        try
        {
            GestureRecorded?.Invoke(this, gesture);
        }
#pragma warning disable CA1031 // Exceptions must never cross the native hook boundary.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine(ex);
        }
    }

    private static HotkeyModifiers ModifierFor(uint vk) => vk switch
    {
        0x10 or 0xA0 or 0xA1 => HotkeyModifiers.Shift,
        0x11 or 0xA2 or 0xA3 => HotkeyModifiers.Control,
        0x12 or 0xA4 or 0xA5 => HotkeyModifiers.Alt,
        0x5B or 0x5C => HotkeyModifiers.Win,
        _ => HotkeyModifiers.None,
    };

    public void Dispose() => Stop();
}
