namespace Ruedi.Core.Search;

/// <summary>
/// How loosely a title may match when nothing better does (the last tier of <see cref="SearchRanking"/>): the
/// "Fuzzy matches" setting.
/// </summary>
public enum FuzzyMatching
{
    /// <summary>No fuzzy matches: only the start, word starts, initials and parts of words.</summary>
    Off,

    /// <summary>
    /// Pieces that start words, in order ("vscode" → Visual Studio Code), or, from three letters on, a typo inside one
    /// word, starting at its start and spreading at most two letters more than typed ("notepd" → Notepad). Letters
    /// scattered across words don't count. The default.
    /// </summary>
    Strict,

    /// <summary>The letters in order anywhere, up to three skipped letters per typed one ("msedge" → Microsoft Edge).</summary>
    Loose,
}
