namespace Ruedi.Core.Hotkeys;

[Flags]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1028", Justification = "Mirrors the Win32 MOD_* flags (UINT).")]
public enum HotkeyModifiers : uint
{
    None = 0,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,
}

/// <summary>A global hotkey such as "Alt+Space", expressed as Win32 modifiers and a virtual-key code.</summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, uint VirtualKey)
{
    public static readonly HotkeyGesture Default = new(HotkeyModifiers.Alt, 0x20);

    private static readonly Dictionary<string, uint> NamedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Space"] = 0x20,
        ["Enter"] = 0x0D,
        ["Tab"] = 0x09,
        ["Esc"] = 0x1B,
        ["Escape"] = 0x1B,
        ["Backspace"] = 0x08,
        ["Insert"] = 0x2D,
        ["Delete"] = 0x2E,
        ["Home"] = 0x24,
        ["End"] = 0x23,
        ["PageUp"] = 0x21,
        ["PageDown"] = 0x22,
        ["Up"] = 0x26,
        ["Down"] = 0x28,
        ["Left"] = 0x25,
        ["Right"] = 0x27,
        ["`"] = 0xC0,
        [";"] = 0xBA,
        ["."] = 0xBE,
        [","] = 0xBC,
        ["/"] = 0xBF,
        ["="] = 0xBB,
        ["-"] = 0xBD,
        ["["] = 0xDB,
        ["\\"] = 0xDC,
        ["]"] = 0xDD,
        ["'"] = 0xDE,
        ["PrintScreen"] = 0x2C,
        ["Pause"] = 0x13,
    };

    /// <summary>Parses strings like "Alt+Space", "Ctrl+Shift+K" or "Win+Alt+F5".</summary>
    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            var mod = parts[i].ToLowerInvariant() switch
            {
                "alt" => HotkeyModifiers.Alt,
                "ctrl" or "control" => HotkeyModifiers.Control,
                "shift" => HotkeyModifiers.Shift,
                "win" or "windows" => HotkeyModifiers.Win,
                _ => (HotkeyModifiers?)null,
            };
            if (mod is null)
            {
                return false;
            }

            modifiers |= mod.Value;
        }

        if (!TryParseKey(parts[^1], out var vk))
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers, vk);
        return true;
    }

    private static bool TryParseKey(string key, out uint vk)
    {
        if (NamedKeys.TryGetValue(key, out vk))
        {
            return true;
        }

        if (key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]))
        {
            vk = char.ToUpperInvariant(key[0]);
            return true;
        }

        if (key.Length is 2 or 3 && (key[0] is 'F' or 'f') && int.TryParse(key.AsSpan(1), out var f) && f is >= 1 and <= 24)
        {
            vk = (uint)(0x70 + f - 1);
            return true;
        }

        // Keys without a friendly name round-trip as their virtual-key code, e.g. "VK6B".
        if (key.Length is 3 or 4 && key.StartsWith("VK", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(key.AsSpan(2), System.Globalization.NumberStyles.HexNumber, null, out vk) && vk is > 0 and < 0xFF)
        {
            return true;
        }

        vk = 0;
        return false;
    }

    /// <summary>Virtual-key codes of Shift, Ctrl, Alt and the Windows keys (generic, left and right).</summary>
    public static bool IsModifierKey(uint vk) =>
        vk is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5);

    /// <summary>
    /// A global hotkey needs at least one modifier other than Shift (Shift+A would hijack typing)
    /// and a non-modifier key.
    /// </summary>
    public bool IsValidGlobalHotkey =>
        VirtualKey != 0 &&
        !IsModifierKey(VirtualKey) &&
        (Modifiers & (HotkeyModifiers.Alt | HotkeyModifiers.Control | HotkeyModifiers.Win)) != 0;

    /// <summary>Display parts in canonical order, e.g. ["Ctrl", "Alt", "K"] — one keycap each.</summary>
    public IReadOnlyList<string> GetParts() => ToString().Split('+');

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }
        if (Modifiers.HasFlag(HotkeyModifiers.Win))
        {
            parts.Add("Win");
        }
        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }
        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        // VirtualKey 0 = only modifiers held so far (shown live while recording).
        if (VirtualKey != 0)
        {
            parts.Add(KeyName(VirtualKey));
        }

        return string.Join('+', parts);
    }

    private static string KeyName(uint vk)
    {
        var name = NamedKeys.FirstOrDefault(kv => kv.Value == vk && kv.Key != "Escape").Key;
        if (name is not null)
        {
            return name;
        }

        if (vk is >= 0x70 and <= 0x87)
        {
            return $"F{vk - 0x70 + 1}";
        }

        if (vk is >= '0' and <= '9' or >= 'A' and <= 'Z')
        {
            return ((char)vk).ToString();
        }

        return $"VK{vk:X2}";
    }
}
