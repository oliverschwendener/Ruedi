using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ruedi.Translator.Core;

/// <summary>A language DeepL translates into.</summary>
/// <param name="Code">DeepL's code: "DE", "EN-US", "PT-BR", "ZH-HANS".</param>
/// <param name="Culture">The matching .NET culture, for its name: "de", "en-US", "zh-Hans".</param>
public sealed record TargetLanguage(string Code, string Culture)
{
    /// <summary>The language named in itself, as language pickers do: "Deutsch", "English (United States)", "Français".</summary>
    public string Name => LanguageNames.Of(Culture);
}

/// <summary>The languages DeepL translates into, and the user's default among them.</summary>
public static class TargetLanguages
{
    /// <summary>Every target language DeepL offers (its API's list), by code.</summary>
    public static readonly IReadOnlyList<TargetLanguage> All =
    [
        new("AR", "ar"), new("BG", "bg"), new("CS", "cs"), new("DA", "da"), new("DE", "de"), new("EL", "el"),
        new("EN-GB", "en-GB"), new("EN-US", "en-US"), new("ES", "es"), new("ET", "et"), new("FI", "fi"),
        new("FR", "fr"), new("HU", "hu"), new("ID", "id"), new("IT", "it"), new("JA", "ja"), new("KO", "ko"),
        new("LT", "lt"), new("LV", "lv"), new("NB", "nb"), new("NL", "nl"), new("PL", "pl"), new("PT-BR", "pt-BR"),
        new("PT-PT", "pt-PT"), new("RO", "ro"), new("RU", "ru"), new("SK", "sk"), new("SL", "sl"), new("SV", "sv"),
        new("TR", "tr"), new("UK", "uk"), new("ZH-HANS", "zh-Hans"), new("ZH-HANT", "zh-Hant"),
    ];

    public static TargetLanguage? ByCode(string? code) =>
        All.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The target matching <paramref name="ui"/> (the Windows display language): "de-CH" → German, "en-GB" → British
    /// English, other English → American, "pt-BR" → Brazilian Portuguese, "zh-TW" → traditional Chinese. English (US)
    /// when DeepL doesn't offer it.
    /// </summary>
    public static TargetLanguage DefaultFor(CultureInfo ui)
    {
        var name = ui.Name;
        var language = ui.TwoLetterISOLanguageName;
        var code = language switch
        {
            "en" => name.Equals("en-GB", StringComparison.OrdinalIgnoreCase) ? "EN-GB" : "EN-US",
            "pt" => name.Equals("pt-BR", StringComparison.OrdinalIgnoreCase) ? "PT-BR" : "PT-PT",
            "zh" => name.Contains("Hant", StringComparison.OrdinalIgnoreCase) || name is "zh-TW" or "zh-HK" or "zh-MO" ? "ZH-HANT" : "ZH-HANS",
            "no" or "nn" => "NB",
            _ => language.ToUpperInvariant(),
        };
        return ByCode(code) ?? All.First(l => l.Code == "EN-US");
    }
}

/// <summary>A language DeepL translates from: "DE", "EN" (no variants: DeepL reads British and American English alike).</summary>
public sealed record SourceLanguage(string Code)
{
    /// <summary>The language named in itself: "Deutsch", "English".</summary>
    public string Name => LanguageNames.OfDetected(Code);
}

/// <summary>The languages DeepL translates from, and "detect it", the default.</summary>
public static class SourceLanguages
{
    /// <summary>The value of "detect the language": no source language is sent, DeepL detects it.</summary>
    public const string Detect = "auto";

    /// <summary>Every source language: the target languages without their variants ("EN-GB", "EN-US" → "EN").</summary>
    public static readonly IReadOnlyList<SourceLanguage> All =
        [.. TargetLanguages.All.Select(static l => l.Code.Split('-')[0]).Distinct().Select(static c => new SourceLanguage(c))];

    /// <summary>The source language with <paramref name="code"/>; null for "detect" or an unknown code.</summary>
    public static SourceLanguage? ByCode(string? code) =>
        All.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Language names in their own language, capitalized ("français" → "Français").</summary>
public static class LanguageNames
{
    /// <summary>The name of <paramref name="culture"/> in itself; the code itself if .NET doesn't know it.</summary>
    public static string Of(string culture)
    {
        try
        {
            var native = CultureInfo.GetCultureInfo(culture).NativeName;
            return native.Length == 0 ? culture : char.ToUpper(native[0], CultureInfo.GetCultureInfo(culture)) + native[1..];
        }
        catch (CultureNotFoundException)
        {
            return culture;
        }
    }

    /// <summary>The name of a language DeepL detected ("DE", "EN", "PT"), in itself.</summary>
    public static string OfDetected(string code) => Of(code.ToLowerInvariant());
}

/// <summary>What went wrong when asking DeepL; each has its own hint in the result list.</summary>
public enum TranslationProblem
{
    /// <summary>No API key entered yet.</summary>
    MissingKey,

    /// <summary>DeepL refused the key (HTTP 403).</summary>
    InvalidKey,

    /// <summary>The month's free characters are used up (HTTP 456).</summary>
    QuotaExceeded,

    /// <summary>No connection, a time-out, or DeepL is down or busy.</summary>
    Unavailable,
}

/// <summary>A translation DeepL made.</summary>
/// <param name="Text">What was typed.</param>
/// <param name="Translated">DeepL's translation.</param>
/// <param name="DetectedSource">The language DeepL detected: "DE", "EN".</param>
/// <param name="Target">The language translated into.</param>
public sealed record Translation(string Text, string Translated, string DetectedSource, TargetLanguage Target)
{
    /// <summary>"Deutsch → English (United States)".</summary>
    public string Direction => $"{LanguageNames.OfDetected(DetectedSource)} → {Target.Name}";

    /// <summary>The same text on DeepL's website, to tweak the translation there.</summary>
    public string WebUrl =>
        $"https://www.deepl.com/translator#{DetectedSource.ToLowerInvariant()}/{Target.Code.ToLowerInvariant()}/{Uri.EscapeDataString(Text)}";
}

/// <summary>DeepL's translation API (v2): the request Ruedi sends and how it reads the answer.</summary>
public static class DeepLApi
{
    /// <summary>Free keys end in ":fx" and go to the free API; all others to the paid one.</summary>
    public static Uri TranslateUrl(string apiKey) =>
        new(apiKey.Trim().EndsWith(":fx", StringComparison.OrdinalIgnoreCase)
            ? "https://api-free.deepl.com/v2/translate"
            : "https://api.deepl.com/v2/translate");

    /// <summary>The value of the Authorization header.</summary>
    public static string Authorization(string apiKey) => "DeepL-Auth-Key " + apiKey.Trim();

    /// <summary>The JSON body: one text, the target language, and the source language unless DeepL detects it (null).</summary>
    public static string RequestBody(string text, TargetLanguage target, SourceLanguage? source = null)
    {
        var body = new JsonObject
        {
            ["text"] = new JsonArray(JsonValue.Create(text.Trim())),
            ["target_lang"] = target.Code,
        };
        if (source is not null)
        {
            body["source_lang"] = source.Code;
        }

        return body.ToJsonString();
    }

    /// <summary>The translation in DeepL's answer, or null if the answer isn't one.</summary>
    public static Translation? ParseResponse(string json, string text, TargetLanguage target)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var first = FirstTranslation(document.RootElement);
            if (StringProperty(first, "text") is { } translation)
            {
                var source = StringProperty(first, "detected_source_language");
                return new Translation(text.Trim(), translation, source ?? string.Empty, target);
            }
        }
        catch (JsonException)
        {
            // Not DeepL's answer (a proxy's error page, say).
        }

        return null;
    }

    /// <summary>The first object in the root object's "translations" array, if the answer has that shape.</summary>
    private static JsonElement? FirstTranslation(JsonElement root) =>
        root.ValueKind == JsonValueKind.Object
        && root.TryGetProperty("translations", out var translations)
        && translations.ValueKind == JsonValueKind.Array
        && translations.GetArrayLength() > 0
        && translations[0].ValueKind == JsonValueKind.Object
            ? translations[0]
            : null;

    /// <summary>The string value of <paramref name="name"/> on <paramref name="element"/>; null if missing or not a string.</summary>
    private static string? StringProperty(JsonElement? element, string name) =>
        element is { } value
        && value.TryGetProperty(name, out var property)
        && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    /// <summary>What an unsuccessful HTTP status means for the user.</summary>
    public static TranslationProblem ProblemFor(int statusCode) => statusCode switch
    {
        401 or 403 => TranslationProblem.InvalidKey,
        456 => TranslationProblem.QuotaExceeded,
        _ => TranslationProblem.Unavailable,
    };
}
