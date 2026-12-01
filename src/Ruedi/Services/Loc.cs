using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;
using Ruedi.Core.Hotkeys;

namespace Ruedi.Services;

/// <summary>
/// Localized strings for code (XAML uses x:Uid). MRT Core picks the resources matching the user's
/// Windows display language and falls back to the project's DefaultLanguage (en-US).
/// </summary>
internal static class Loc
{
    private static readonly ResourceLoader Loader = new();

    public static string Get(string key) => TryGet(key) ?? key;

    public static string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);

    /// <summary>Keycap labels as printed on the user's keyboard, e.g. "Strg" for Ctrl in German.</summary>
    public static IReadOnlyList<string> KeyParts(HotkeyGesture gesture) =>
        gesture.GetParts().Where(static p => p.Length > 0).Select(static p => TryGet($"Key_{p}") ?? p).ToList();

    /// <summary>A shortcut for running text, e.g. "Strg+Alt+K".</summary>
    public static string Shortcut(HotkeyGesture gesture) => string.Join('+', KeyParts(gesture));

    private static string? TryGet(string key)
    {
        try
        {
            var value = Loader.GetString(key);
            return string.IsNullOrEmpty(value) ? null : value;
        }
#pragma warning disable CA1031 // A missing string must never break the UI; the caller falls back to the key text.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }
}
