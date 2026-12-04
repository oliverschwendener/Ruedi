namespace Ruedi.ViewModels;

/// <summary>One row of the launcher's keyboard shortcuts on the settings page: what it does and its keycaps.</summary>
/// <param name="Title">What the keys do, localized.</param>
/// <param name="Keys">The keycap labels, as printed on the user's keyboard ("Strg" for Ctrl in German).</param>
/// <param name="AutomationName">The title and the keys as one phrase, for screen readers.</param>
public sealed record KeyboardShortcutRow(string Title, IReadOnlyList<string> Keys, string AutomationName);
