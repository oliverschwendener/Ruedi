using System.Globalization;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;

namespace Ruedi.Translator.Core;

/// <summary>A hint in place of a translation: what's wrong, and where to fix it.</summary>
/// <param name="Title">"Enter your DeepL API key". Localized.</param>
/// <param name="Subtitle">"Free at DeepL · Enter opens the settings". Localized.</param>
/// <param name="WebsiteUrl">For a problem with the API: the same text on DeepL's website, to translate there instead.</param>
public sealed record TranslationHint(TranslationProblem Problem, string Title, string Subtitle, string? WebsiteUrl = null);

/// <summary>The translator as a scope of the main search, and what a translation shows.</summary>
public static class TranslatorResults
{
    public const string ProviderId = "translator";

    /// <summary>The scope's ID: DeepL, the service behind it.</summary>
    public const string ScopeId = "deepl";

    public const string IconKey = "deepl";

    /// <summary>The scope's options: the language translated from (or "detect"), and into.</summary>
    public const string SourceChoiceId = "source", TargetChoiceId = "target";

    /// <param name="title">"Translate with DeepL", localized.</param>
    /// <param name="placeholder">"Text to translate", localized.</param>
    /// <param name="keywords">"translate, übersetzen, …", localized.</param>
    /// <param name="sourceTitle">"Source language", localized.</param>
    /// <param name="detectTitle">"Detect language", the source language's first option, localized.</param>
    /// <param name="targetTitle">"Target language", localized.</param>
    /// <param name="target">The preselected target language (<see cref="TranslatorDefaults.TargetFor"/>).</param>
    /// <param name="source">The preselected source language's code, or <see cref="SourceLanguages.Detect"/>.</param>
    public static SearchScope Scope(
        string title, string placeholder, IReadOnlyList<string> keywords, string sourceTitle, string detectTitle, string targetTitle,
        TargetLanguage target, string source = SourceLanguages.Detect) =>
        new(ScopeId, "DeepL", title, placeholder, keywords, IconKey,
            [
                new ScopeChoice(SourceChoiceId, sourceTitle, TranslatorDefaults.SourceOptions(detectTitle), SourceLanguages.ByCode(source)?.Code ?? SourceLanguages.Detect),
                new ScopeChoice(
                    TargetChoiceId,
                    targetTitle,
                    TranslatorDefaults.TargetOptions(),
                    target.Code,
                    IsMain: true), // picked far more often than the source: Ctrl+L
            ],
            ScopeLayout.TextEditor); // two text boxes: what to translate, and the translation

    /// <summary>The translation, at the top; never a favorite (it only exists for this text).</summary>
    public static SearchResult ToResult(Translation translation) =>
        new(ProviderId, "translation", translation.Translated)
        {
            Subtitle = translation.Direction,
            IconKey = IconKey,
            Data = translation,
            Score = SearchRanking.AnswerScore,
            CanBeFavorite = false,
        };

    /// <summary>A hint in place of the translation, with what fixes it (see <see cref="TranslatorActions.For"/>).</summary>
    public static SearchResult ToResult(TranslationHint hint) =>
        new(ProviderId, "hint", hint.Title)
        {
            Subtitle = hint.Subtitle,
            IconKey = IconKey,
            Data = hint,
            IsNotice = true, // a message, not a translation: the editor shows it as a notice bar
            Score = SearchRanking.AnswerScore,
            CanBeFavorite = false,
        };
}

/// <summary>
/// The languages the translator starts with, as settings (Settings → Translator): a source language or "detect", and a
/// target language or "the Windows language". Each translation can still pick others in the header.
/// </summary>
public static class TranslatorDefaults
{
    public const string SourceSettingKey = "defaultSource", TargetSettingKey = "defaultTarget";

    /// <summary>The default target "the Windows language": follows the display language when it changes.</summary>
    public const string WindowsLanguage = "windows";

    /// <summary>"Detect language" first, then every source language by name.</summary>
    public static IReadOnlyList<SettingOption> SourceOptions(string detectTitle) =>
        [new SettingOption(SourceLanguages.Detect, detectTitle), .. SourceLanguages.All
            .OrderBy(static l => l.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(static l => new SettingOption(l.Code, l.Name))];

    /// <summary>Every target language by name.</summary>
    public static IReadOnlyList<SettingOption> TargetOptions() =>
        [.. TargetLanguages.All
            .OrderBy(static l => l.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(static l => new SettingOption(l.Code, l.Name))];

    /// <summary>The setting's options: "Windows language (Deutsch)" first, then every target language.</summary>
    /// <param name="windowsTitle">"Windows language", localized.</param>
    public static IReadOnlyList<SettingOption> TargetSettingOptions(string windowsTitle, CultureInfo ui) =>
        [new SettingOption(WindowsLanguage, $"{windowsTitle} ({TargetLanguages.DefaultFor(ui).Name})"), .. TargetOptions()];

    /// <summary>The target the setting names; the one matching <paramref name="ui"/> for "Windows language" or an unknown code.</summary>
    public static TargetLanguage TargetFor(string? setting, CultureInfo ui) =>
        setting == WindowsLanguage ? TargetLanguages.DefaultFor(ui) : TargetLanguages.ByCode(setting) ?? TargetLanguages.DefaultFor(ui);
}
/// <summary>The actions of a translation or a hint; the first runs on Enter.</summary>
public static class TranslatorActions
{
    private const uint Enter = 0x0D;

    public static readonly ResultAction CopyTranslation = new(
        "copyTranslation", "Action_CopyTranslation", "", ActionEffect.Copies, new HotkeyGesture(HotkeyModifiers.None, Enter)); // Copy

    /// <summary>"Guten Morgen → Good morning".</summary>
    public static readonly ResultAction CopyBoth = new(
        "copyBoth", "Action_CopyBoth", "", ActionEffect.Copies,
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

    /// <summary>The same text on DeepL's website, to try alternatives there.</summary>
    public static readonly ResultAction OpenInDeepL = new(
        "openInDeepL", "Action_OpenInDeepL", "", ActionEffect.Opens, // Globe
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x0D));

    /// <summary>
    /// A translation: copy it, copy both, open on DeepL's website. A key problem: open the settings page to enter one
    /// (the launcher's action). DeepL unavailable or the quota used up: translate on DeepL's website instead.
    /// </summary>
    public static IReadOnlyList<ResultAction> For(SearchResult result) => result.Data switch
    {
        Translation => [CopyTranslation, CopyBoth, OpenInDeepL],
        TranslationHint { Problem: TranslationProblem.MissingKey or TranslationProblem.InvalidKey } => [LauncherActions.OpenSourceSettings],
        TranslationHint { WebsiteUrl: not null } => [OpenWebsite],
        _ => [],
    };

    /// <summary>For a hint: the text on DeepL's website, Enter.</summary>
    public static readonly ResultAction OpenWebsite = new(
        "openWebsite", "Action_OpenInDeepL", "", ActionEffect.Opens, new HotkeyGesture(HotkeyModifiers.None, Enter)); // Globe

    /// <summary>The website for <paramref name="text"/> when DeepL's API can't help: it detects the language itself.</summary>
    public static string WebsiteFor(string text, TargetLanguage target, SourceLanguage? source = null) =>
        $"https://www.deepl.com/translator#{source?.Code.ToLowerInvariant() ?? "auto"}/{target.Code.ToLowerInvariant()}/{Uri.EscapeDataString(text.Trim())}";

    /// <summary>What a copy action puts on the clipboard, or null.</summary>
    public static string? TextFor(Translation translation, ResultAction action) =>
        action == CopyTranslation ? translation.Translated
        : action == CopyBoth ? $"{translation.Text} → {translation.Translated}"
        : null;

    public static readonly IReadOnlyList<ResultAction> All = [CopyTranslation, CopyBoth, OpenInDeepL, OpenWebsite];
}
