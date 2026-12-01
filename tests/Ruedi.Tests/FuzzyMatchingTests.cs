using Ruedi.Core.Search;
using Ruedi.Core.Settings;

namespace Ruedi.Tests;

/// <summary>The "Fuzzy matches" setting: off, strict (the default) or loose (as before the setting).</summary>
public sealed class FuzzyMatchingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private static bool Matches(string query, string name, FuzzyMatching fuzziness) =>
        SearchRanking.Score(query, name, fuzziness) > 0;

    [Theory]
    //          query       name                              off    strict  loose
    [InlineData("notepd", "Notepad", false, true, true)]                         // typo inside a word
    [InlineData("spotfy", "Spotify", false, true, true)]
    [InlineData("vscode", "Visual Studio Code", false, true, true)]              // pieces starting words
    [InlineData("mtea", "Microsoft Teams", false, true, true)]
    [InlineData("suchen", "Mauszeiger und Toucheingabe", false, false, true)]    // letters scattered across words
    [InlineData("msedge", "Microsoft Edge", false, false, true)]                 // "ms" isn't a word's start
    [InlineData("ps", "1Password", false, false, true)]                          // two letters: no typo
    public void EachLevel_FindsWhatItShould(string query, string name, bool off, bool strict, bool loose)
    {
        Assert.Equal(off, Matches(query, name, FuzzyMatching.Off));
        Assert.Equal(strict, Matches(query, name, FuzzyMatching.Strict));
        Assert.Equal(loose, Matches(query, name, FuzzyMatching.Loose));
    }

    [Theory]
    [InlineData("note", "Notepad")]                // start
    [InlineData("code", "Visual Studio Code")]     // word start
    [InlineData("vsc", "Visual Studio Code")]      // initials
    [InlineData("suchen", "Google durchsuchen")]   // part of a word
    public void BetterMatches_DontDependOnTheLevel(string query, string name)
    {
        Assert.True(Matches(query, name, FuzzyMatching.Off));
        Assert.Equal(SearchRanking.Score(query, name, FuzzyMatching.Off), SearchRanking.Score(query, name, FuzzyMatching.Loose));
    }

    [Fact]
    public void StrictTypo_MayNotSpreadTooFar()
    {
        Assert.True(Matches("notpd", "Notepad", FuzzyMatching.Strict));    // spreads 2 more than typed: fine
        Assert.False(Matches("nted", "Notepad", FuzzyMatching.Strict));    // n…t…e…d: 7 letters for 4 typed
    }

    [Fact]
    public void FuzzyMatches_RankBelowEveryOtherTier()
    {
        var score = SearchRanking.Score("vscode", "Visual Studio Code", FuzzyMatching.Strict);
        Assert.InRange(score, SearchRanking.FuzzyMinScore, SearchRanking.FuzzyMaxScore);
    }

    [Fact]
    public void Highlights_FollowTheLevel()
    {
        Assert.Empty(SearchRanking.Highlights("suchen", "Mauszeiger und Toucheingabe", FuzzyMatching.Strict));
        Assert.NotEmpty(SearchRanking.Highlights("suchen", "Mauszeiger und Toucheingabe", FuzzyMatching.Loose));
    }

    // ----- The setting -----

    [Fact]
    public void Setting_IsStrict_ByDefault_AlsoForOlderSettingsFiles()
    {
        Assert.Equal(FuzzyMatching.Strict, new LauncherSettings().FuzzyMatching);
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, """{ "hotkey": "Alt+Space" }""");
        Assert.Equal(FuzzyMatching.Strict, new SettingsStore(path).Load().FuzzyMatching);
    }

    [Fact]
    public void Setting_SurvivesSavingAndLoading_AsAReadableName()
    {
        var path = Path.Combine(_folder, "settings.json");
        var store = new SettingsStore(path);
        Assert.True(store.TrySave(new LauncherSettings { FuzzyMatching = FuzzyMatching.Loose }));
        Assert.Equal(FuzzyMatching.Loose, store.Load().FuzzyMatching);
        Assert.Contains("\"fuzzyMatching\": \"Loose\"", File.ReadAllText(path), StringComparison.Ordinal);
    }
}
