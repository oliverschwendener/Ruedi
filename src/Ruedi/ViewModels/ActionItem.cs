using Microsoft.UI.Xaml;
using Ruedi.Core.Actions;
using Ruedi.Services;

namespace Ruedi.ViewModels;

/// <summary>One row of the action panel: a <see cref="ResultAction"/>, localized for display.</summary>
public sealed class ActionItem
{
    /// <param name="title">Localized by whoever owns the action: the result's provider, or the launcher.</param>
    public ActionItem(ResultAction action, string title)
    {
        Action = action;
        Title = title;
        ShortcutParts = action.Shortcut is { } gesture ? Loc.KeyParts(gesture) : [];
    }

    public ResultAction Action { get; }

    public string Title { get; }

    /// <summary>Segoe Fluent Icons glyph.</summary>
    public string Glyph => Action.Glyph;

    /// <summary>Localized keycaps, e.g. ["Strg", "Umschalt", "Eingabe"]; empty when the action has no shortcut.</summary>
    public IReadOnlyList<string> ShortcutParts { get; }

    public Visibility ShortcutVisibility => ShortcutParts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Read by screen readers, e.g. "Run as administrator, Ctrl+Shift+Enter".</summary>
    public override string ToString() =>
        ShortcutParts.Count > 0 ? $"{Title}, {string.Join('+', ShortcutParts)}" : Title;
}
