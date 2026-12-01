using Ruedi.Core.Actions;
using Ruedi.Core.Commands;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Tests;

public class RuediCommandsTests
{
    private static readonly LocalizedCommand[] Commands =
    [
        new(RuediCommand.OpenSettings, "Open Ruedi settings", ["preferences", "options"]),
        new(RuediCommand.ResetPosition, "Reset launcher position", ["center", "move window"]),
        new(RuediCommand.Quit, "Quit Ruedi", ["exit", "close", "shut down"]),
    ];

    private static List<string> Titles(string query) =>
        RuediCommands.Search(Commands, query).ConvertAll(static r => r.Title);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyQuery_ListsEveryCommand_Alphabetically(string query) =>
        Assert.Equal(["Open Ruedi settings", "Quit Ruedi", "Reset launcher position"], Titles(query));

    [Theory]
    [InlineData("quit", "Quit Ruedi")]
    [InlineData("settings", "Open Ruedi settings")]
    [InlineData("reset pos", "Reset launcher position")]
    public void FindsByTitle(string query, string title) => Assert.Equal([title], Titles(query));

    [Theory]
    [InlineData("exit", "Quit Ruedi")]
    [InlineData("shut", "Quit Ruedi")]
    [InlineData("prefer", "Open Ruedi settings")]
    [InlineData("center", "Reset launcher position")]
    public void FindsByKeyword(string query, string title) => Assert.Equal([title], Titles(query));

    [Fact]
    public void AppName_FindsCommandsWithItInTheTitle() =>
        Assert.Equal(["Open Ruedi settings", "Quit Ruedi"], Titles("ruedi")); // equally good: alphabetical

    [Fact]
    public void SingleLetter_MatchesTitlesOnly() => Assert.Equal(["Quit Ruedi"], Titles("q"));

    [Theory]
    [InlineData("tings", "Open Ruedi settings")] // part of a word, like every title in Ruedi
    [InlineData("qr", "Quit Ruedi")]             // fuzzy
    public void Titles_AreMatchedLikeEverywhere(string query, string title) => Assert.Equal([title], Titles(query));

    [Fact]
    public void UnrelatedQueries_FindNothing() => Assert.Empty(Titles("calculator"));

    [Fact]
    public void Results_AreFavoritable_ByCommandName()
    {
        var result = Assert.Single(RuediCommands.Search(Commands, "quit"));
        Assert.Equal(SearchResult.MakeId(RuediCommands.ProviderId, nameof(RuediCommand.Quit)), result.Id);
        Assert.True(result.CanBeFavorite);
        Assert.Equal(RuediCommand.Quit, RuediCommands.CommandOf(result)?.Command);
    }

    [Fact]
    public void OnlyQuitting_AsksFirst() =>
        Assert.Equal(
            [RuediCommand.Quit],
            RuediCommands.All.Where(static c => ActionPolicy.NeedsConfirmation(RuediCommands.RunAction(c))));

    [Fact]
    public void RunAction_IsTitledLikeTheCommand_AndRunsOnEnter()
    {
        var action = RuediCommands.RunAction(RuediCommand.OpenSettings);
        Assert.Equal(RuediCommands.TitleKey(RuediCommand.OpenSettings), action.TitleKey);
        Assert.Equal(ActionEffect.Opens, action.Effect);
        Assert.Equal(new HotkeyGesture(HotkeyModifiers.None, 0x0D), action.Shortcut);
        // A fresh instance each time, equal to the last: the provider recognizes it by value.
        Assert.Equal(action, RuediCommands.RunAction(RuediCommand.OpenSettings));
    }

    [Fact]
    public void ParseKeywords_TrimsAndDropsEmptyEntries() =>
        Assert.Equal(["exit", "close", "stop"], TitleKeywordSearch.ParseKeywords("exit, close , ,stop"));

    [Fact]
    public void EveryCommand_HasATitleAndKeywordsInEveryLanguage()
    {
        var strings = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Strings.txt"))
            .Where(static line => line.Length > 0 && !line.StartsWith('#'))
            .Select(static line => line.Split('|'))
            .ToDictionary(static parts => parts[0], static parts => parts[1..]);

        var keys = RuediCommands.All
            .SelectMany(static c => new[] { RuediCommands.TitleKey(c), RuediCommands.KeywordsKey(c) })
            .Concat(RuediCommands.All.Select(static c => RuediCommands.RunAction(c).ConfirmationKey).OfType<string>()
                .SelectMany(static k => new[] { k, RuediCommands.ConfirmationDetailsKey(k) }))
            .Append("Confirmation_Cancel");
        Assert.All(keys, key =>
        {
            Assert.True(strings.TryGetValue(key, out var texts), $"missing string {key}");
            Assert.All(texts!, text => Assert.False(string.IsNullOrWhiteSpace(text), $"empty translation of {key}"));
        });
    }

    // The action panel shows a glyph in front of every action; one without looks broken next to the others.
    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(RuediCommands.All.Select(RuediCommands.RunAction).Concat([LauncherActions.AddToFavorites, LauncherActions.RemoveFromFavorites, LauncherActions.Hide]), static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));
}
