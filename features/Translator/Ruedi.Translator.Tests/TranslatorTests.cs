using System.Globalization;
using System.Text.Json;
using Ruedi.Core.Actions;
using Ruedi.Core.Search;
using Ruedi.Translator.Core;

namespace Ruedi.Translator.Tests;

public class TranslatorTests
{
    private static readonly TargetLanguage English = TargetLanguages.ByCode("EN-US")!;

    // ----- Target languages -----

    [Theory]
    [InlineData("de-CH", "DE")]
    [InlineData("de-DE", "DE")]
    [InlineData("en-GB", "EN-GB")]
    [InlineData("en-US", "EN-US")]
    [InlineData("en-AU", "EN-US")]
    [InlineData("pt-BR", "PT-BR")]
    [InlineData("pt-PT", "PT-PT")]
    [InlineData("zh-CN", "ZH-HANS")]
    [InlineData("zh-TW", "ZH-HANT")]
    [InlineData("nb-NO", "NB")]
    [InlineData("fr-CA", "FR")]
    [InlineData("ga-IE", "EN-US")] // Irish: DeepL doesn't translate into it
    public void Default_IsTheWindowsLanguage_WhereDeepLHasIt(string windows, string code) =>
        Assert.Equal(code, TargetLanguages.DefaultFor(CultureInfo.GetCultureInfo(windows)).Code);

    [Fact]
    public void Languages_AreNamedInThemselves()
    {
        Assert.Equal("Deutsch", TargetLanguages.ByCode("DE")!.Name);
        Assert.Equal("Français", TargetLanguages.ByCode("FR")!.Name); // capitalized
        Assert.StartsWith("English", English.Name, StringComparison.Ordinal);
        Assert.All(TargetLanguages.All, static l => Assert.False(string.IsNullOrWhiteSpace(l.Name)));
        Assert.Equal(TargetLanguages.All.Count, TargetLanguages.All.Select(static l => l.Name).Distinct().Count());
    }

    // ----- The API -----

    [Theory]
    [InlineData("abc-123:fx", "https://api-free.deepl.com/v2/translate")]
    [InlineData(" abc-123:FX ", "https://api-free.deepl.com/v2/translate")]
    [InlineData("abc-123", "https://api.deepl.com/v2/translate")]
    public void FreeKeys_UseTheFreeApi(string key, string url) => Assert.Equal(url, DeepLApi.TranslateUrl(key).ToString());

    [Fact]
    public void Request_SendsTheTextAndTarget_AndLetsDeepLDetectTheSource()
    {
        using var body = JsonDocument.Parse(DeepLApi.RequestBody("  Guten \"Morgen\"  ", English));
        Assert.Equal("Guten \"Morgen\"", body.RootElement.GetProperty("text")[0].GetString());
        Assert.Equal("EN-US", body.RootElement.GetProperty("target_lang").GetString());
        Assert.False(body.RootElement.TryGetProperty("source_lang", out _));
        Assert.Equal("DeepL-Auth-Key abc:fx", DeepLApi.Authorization(" abc:fx "));
    }

    [Fact]
    public void Request_NamesTheSourceLanguage_OnlyWhenPicked()
    {
        using var body = JsonDocument.Parse(DeepLApi.RequestBody("Gift", English, SourceLanguages.ByCode("DE")));
        Assert.Equal("DE", body.RootElement.GetProperty("source_lang").GetString());
        Assert.Null(SourceLanguages.ByCode(SourceLanguages.Detect));
    }

    [Fact]
    public void SourceLanguages_AreTheTargetsWithoutVariants()
    {
        var codes = SourceLanguages.All.Select(static l => l.Code).ToList();
        Assert.Contains("EN", codes);
        Assert.Contains("PT", codes);
        Assert.Contains("ZH", codes);
        Assert.DoesNotContain("EN-US", codes);
        Assert.Equal(codes.Count, codes.Distinct().Count());
        Assert.Equal("Deutsch", SourceLanguages.ByCode("de")!.Name);
    }

    [Fact]
    public void Response_IsRead()
    {
        const string json = """{"translations":[{"detected_source_language":"DE","text":"Good morning"}]}""";
        var translation = DeepLApi.ParseResponse(json, " Guten Morgen ", English)!;
        Assert.Equal(("Guten Morgen", "Good morning", "DE"), (translation.Text, translation.Translated, translation.DetectedSource));
        Assert.StartsWith("Deutsch → English", translation.Direction, StringComparison.Ordinal);
        Assert.Equal("https://www.deepl.com/translator#de/en-us/Guten%20Morgen", translation.WebUrl);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Bad gateway</html>")]
    [InlineData("""{"message":"Wrong endpoint"}""")]
    [InlineData("""{"translations":[]}""")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"x\"")]
    [InlineData("""{"translations":{}}""")]
    [InlineData("""{"translations":[42]}""")]
    [InlineData("""{"translations":[null]}""")]
    [InlineData("""{"translations":[{"text":5}]}""")]
    [InlineData("""{"translations":[{"text":null}]}""")]
    public void AnythingElse_IsNoTranslation(string json) => Assert.Null(DeepLApi.ParseResponse(json, "x", English));

    [Theory]
    [InlineData("""{"translations":[{"text":"Hi","detected_source_language":7}]}""")]
    [InlineData("""{"translations":[{"text":"Hi","detected_source_language":null}]}""")]
    [InlineData("""{"translations":[{"text":"Hi"}]}""")]
    public void UnusableDetectedLanguage_StillTranslates_WithoutIt(string json)
    {
        var translation = DeepLApi.ParseResponse(json, "Hallo", English);
        Assert.Equal(("Hi", ""), (translation?.Translated, translation?.DetectedSource));
    }

    [Theory]
    [InlineData(403, TranslationProblem.InvalidKey)]
    [InlineData(401, TranslationProblem.InvalidKey)]
    [InlineData(456, TranslationProblem.QuotaExceeded)]
    [InlineData(429, TranslationProblem.Unavailable)]
    [InlineData(500, TranslationProblem.Unavailable)]
    public void Errors_GetTheirHint(int status, TranslationProblem problem) => Assert.Equal(problem, DeepLApi.ProblemFor(status));

    // ----- Scope and results -----

    [Fact]
    public void Scope_OffersEveryLanguage_TheDefaultPicked()
    {
        var scope = TranslatorResults.Scope(
            "Translate with DeepL", "Text", ["translate"], "Source language", "Detect language", "Target language", TargetLanguages.ByCode("DE")!);
        Assert.Equal(("deepl", "DeepL"), (scope.Id, scope.Name));

        // Source first (it reads "from → to"), target the main option (Ctrl+L).
        Assert.Equal([TranslatorResults.SourceChoiceId, TranslatorResults.TargetChoiceId], scope.AllChoices.Select(static c => c.Id));
        var target = scope.MainChoice!;
        Assert.Equal(("target", "Target language", "DE"), (target.Id, target.Title, target.Value));
        Assert.Equal(TargetLanguages.All.Count, target.Options.Count);
        Assert.Equal("Deutsch", target.Options[target.SelectedIndex].Title);

        var source = scope.OtherChoice!;
        Assert.Equal(("Source language", SourceLanguages.Detect), (source.Title, source.Value));
        Assert.Equal("Detect language", source.Options[0].Title);
        Assert.Equal(SourceLanguages.All.Count + 1, source.Options.Count);
        Assert.Equal(ScopeLayout.TextEditor, scope.Layout);
    }

    [Fact]
    public void DefaultTarget_IsTheWindowsLanguage_UnlessAnotherIsSet()
    {
        var swiss = CultureInfo.GetCultureInfo("de-CH");
        Assert.Equal("DE", TranslatorDefaults.TargetFor(TranslatorDefaults.WindowsLanguage, swiss).Code);
        Assert.Equal("FR", TranslatorDefaults.TargetFor("FR", swiss).Code);
        Assert.Equal("DE", TranslatorDefaults.TargetFor("XX", swiss).Code); // a language DeepL dropped
        Assert.Equal("DE", TranslatorDefaults.TargetFor(null, swiss).Code);
    }

    [Fact]
    public void DefaultSettings_OfferDetectAndWindowsLanguage_First()
    {
        var sources = TranslatorDefaults.SourceOptions("Detect language");
        Assert.Equal((SourceLanguages.Detect, "Detect language"), (sources[0].Value, sources[0].Title));
        Assert.Equal(SourceLanguages.All.Count + 1, sources.Count);

        var targets = TranslatorDefaults.TargetSettingOptions("Windows language", CultureInfo.GetCultureInfo("de-CH"));
        Assert.Equal((TranslatorDefaults.WindowsLanguage, "Windows language (Deutsch)"), (targets[0].Value, targets[0].Title));
        Assert.Equal(TargetLanguages.All.Count + 1, targets.Count);
    }

    [Fact]
    public void Scope_StartsWithTheDefaultSource()
    {
        var english = TranslatorResults.Scope("Translate", "Text", [], "Source", "Detect", "Target", TargetLanguages.ByCode("DE")!, "EN");
        Assert.Equal("EN", english.ValueOf(TranslatorResults.SourceChoiceId));
        var unknown = TranslatorResults.Scope("Translate", "Text", [], "Source", "Detect", "Target", TargetLanguages.ByCode("DE")!, "XX");
        Assert.Equal(SourceLanguages.Detect, unknown.ValueOf(TranslatorResults.SourceChoiceId));
    }

    [Fact]
    public void Translation_IsTheTopResult_WithItsDirection_NeverAFavorite()
    {
        var result = TranslatorResults.ToResult(new Translation("Guten Morgen", "Good morning", "DE", English));
        Assert.Equal("Good morning", result.Title);
        Assert.StartsWith("Deutsch → ", result.Subtitle, StringComparison.Ordinal);
        Assert.Equal(SearchRanking.AnswerScore, result.Score);
        Assert.False(result.CanBeFavorite);
        Assert.False(result.IsNotice);
        Assert.Equal([TranslatorActions.CopyTranslation, TranslatorActions.CopyBoth, TranslatorActions.OpenInDeepL], TranslatorActions.For(result));
    }

    [Theory]
    [InlineData(TranslationProblem.MissingKey)]
    [InlineData(TranslationProblem.InvalidKey)]
    public void KeyProblems_OpenTheSettings(TranslationProblem problem)
    {
        var hint = TranslatorResults.ToResult(new TranslationHint(problem, "Enter your key", "Free plan: 500,000 characters a month"));
        Assert.Equal([LauncherActions.OpenSourceSettings], TranslatorActions.For(hint));
        Assert.False(hint.CanBeFavorite);
        Assert.True(hint.IsNotice);
    }

    [Theory]
    [InlineData(TranslationProblem.QuotaExceeded)]
    [InlineData(TranslationProblem.Unavailable)]
    public void OtherProblems_OfferDeepLsWebsite(TranslationProblem problem)
    {
        var url = TranslatorActions.WebsiteFor(" Guten Morgen ", English);
        Assert.Equal("https://www.deepl.com/translator#auto/en-us/Guten%20Morgen", url);
        Assert.Equal(
            "https://www.deepl.com/translator#de/en-us/Guten%20Morgen",
            TranslatorActions.WebsiteFor("Guten Morgen", English, SourceLanguages.ByCode("DE")));
        var hint = TranslatorResults.ToResult(new TranslationHint(problem, "Can't reach DeepL", "Try DeepL's website", url));
        Assert.Equal([TranslatorActions.OpenWebsite], TranslatorActions.For(hint));
    }

    [Fact]
    public void Copies_TheTranslation_OrBoth()
    {
        var translation = new Translation("Guten Morgen", "Good morning", "DE", English);
        Assert.Equal("Good morning", TranslatorActions.TextFor(translation, TranslatorActions.CopyTranslation));
        Assert.Equal("Guten Morgen → Good morning", TranslatorActions.TextFor(translation, TranslatorActions.CopyBoth));
        Assert.Null(TranslatorActions.TextFor(translation, TranslatorActions.OpenInDeepL));
    }

    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(TranslatorActions.All, static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));

    [Fact]
    public void Texts_ExistInEveryLanguage()
    {
        var strings = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Strings.txt"))
            .Where(static line => line.Length > 0 && !line.StartsWith('#'))
            .Select(static line => line.Split('|'))
            .ToDictionary(static parts => parts[0], static parts => parts[1..]);

        string[] keys =
        [
            "Source", "Description", "Scope_Title", "Scope_Placeholder", "Scope_Keywords", "TargetLanguage",
            "Setting_ApiKey", "Setting_ApiKeyDescription", "Setting_ApiKeyLink",
        ];
        var hints = Enum.GetValues<TranslationProblem>().SelectMany(static p => new[] { $"Hint_{p}", $"Hint_{p}_Details" });
        Assert.All(
            keys.Concat(hints).Concat(TranslatorActions.All.Select(static a => a.TitleKey)),
            key =>
            {
                Assert.True(strings.TryGetValue(key, out var texts), $"missing string {key}");
                Assert.All(texts!, text => Assert.False(string.IsNullOrWhiteSpace(text), $"empty translation of {key}"));
            });
    }
}
