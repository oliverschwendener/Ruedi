using Ruedi.Core.Actions;
using Ruedi.Core.Search;
using Ruedi.SystemCommands.Core;

namespace Ruedi.SystemCommands.Tests;

public class SystemCommandsTests
{
    private static readonly LocalizedCommand[] Commands =
    [
        new(SystemCommand.Lock, "Lock", ["lock screen"]),
        new(SystemCommand.Sleep, "Sleep", ["suspend", "standby"]),
        new(SystemCommand.SignOut, "Sign out", ["log out", "log off"]),
        new(SystemCommand.Restart, "Restart", ["reboot"]),
        new(SystemCommand.ShutDown, "Shut down", ["shutdown", "power off"]),
        new(SystemCommand.DarkMode, "Switch to dark mode", ["dark mode", "theme"]),
        new(SystemCommand.LightMode, "Switch to light mode", ["light mode", "theme"]),
        new(SystemCommand.EmptyRecycleBin, "Empty Recycle Bin", ["trash"]),
    ];

    private static List<string> Titles(string query, AppTheme theme = AppTheme.Light) =>
        SystemCommandResults.Search(Commands, query, theme).ConvertAll(static r => r.Title);

    [Fact]
    public void EmptyQuery_ListsEveryAvailableCommand_Alphabetically() =>
        Assert.Equal(
            ["Empty Recycle Bin", "Lock", "Restart", "Shut down", "Sign out", "Sleep", "Switch to dark mode"],
            Titles(""));

    [Theory]
    [InlineData(AppTheme.Light, "Switch to dark mode")]
    [InlineData(AppTheme.Dark, "Switch to light mode")]
    public void OnlyTheThemeSwitchThatChangesSomething_IsOffered(AppTheme theme, string offered) =>
        Assert.Equal([offered], Titles("theme", theme));

    [Fact]
    public void UnknownTheme_OffersBothSwitches() =>
        Assert.Equal(["Switch to dark mode", "Switch to light mode"], Titles("switch", AppTheme.Unknown));

    [Theory]
    [InlineData("shut", "Shut down")]
    [InlineData("restart", "Restart")]
    [InlineData("sign", "Sign out")]
    [InlineData("empty", "Empty Recycle Bin")]
    public void FindsByTitle(string query, string title) => Assert.Equal([title], Titles(query));

    [Theory]
    [InlineData("power off", "Shut down")]
    [InlineData("reboot", "Restart")]
    [InlineData("log out", "Sign out")]
    [InlineData("standby", "Sleep")]
    [InlineData("trash", "Empty Recycle Bin")]
    public void FindsByKeyword(string query, string title) => Assert.Equal([title], Titles(query));

    [Fact]
    public void TitleMatches_ComeBeforeKeywordMatches() =>
        // "s": titles only (one letter never matches keywords), best first: start of the title, then of a word, then
        // inside a word ("Restart").
        Assert.Equal(["Shut down", "Sign out", "Sleep", "Switch to dark mode", "Restart"], Titles("s"));

    [Fact]
    public void Titles_AreMatchedLikeEverywhere_EvenWithATypo() => Assert.Equal(["Sleep"], Titles("slep"));

    [Fact]
    public void UnrelatedQueries_FindNothing() => Assert.Empty(Titles("calculator"));

    [Fact]
    public void OnlyCommandsThatCloseAppsOrDeleteFiles_AskFirst() =>
        Assert.Equal(
            [SystemCommand.SignOut, SystemCommand.Restart, SystemCommand.ShutDown, SystemCommand.EmptyRecycleBin],
            SystemCommandResults.All.Where(static c => ActionPolicy.NeedsConfirmation(SystemCommandResults.RunAction(c))));

    [Fact]
    public void RunAction_IsTitledLikeTheCommand_AndHidesTheLauncher()
    {
        var action = SystemCommandResults.RunAction(SystemCommand.ShutDown);
        Assert.Equal(SystemCommandResults.TitleKey(SystemCommand.ShutDown), action.TitleKey);
        Assert.True(ActionPolicy.HidesLauncherFirst(action));
        Assert.Equal(action, SystemCommandResults.RunAction(SystemCommand.ShutDown));
    }

    [Fact]
    public void Results_AreFavoritable_ByCommandName_WithTheirIcon()
    {
        var result = Assert.Single(SystemCommandResults.Search(Commands, "trash", AppTheme.Light));
        Assert.Equal(SearchResult.MakeId(SystemCommandResults.ProviderId, nameof(SystemCommand.EmptyRecycleBin)), result.Id);
        Assert.True(result.CanBeFavorite);
        Assert.Equal(SystemCommandResults.RecycleBinIconKey, result.IconKey);
        Assert.Equal(SystemCommand.EmptyRecycleBin, SystemCommandResults.CommandOf(result)?.Command);
    }

    [Fact]
    public void EveryCommand_HasItsTextsInEveryLanguage()
    {
        var strings = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Strings.txt"))
            .Where(static line => line.Length > 0 && !line.StartsWith('#'))
            .Select(static line => line.Split('|'))
            .ToDictionary(static parts => parts[0], static parts => parts[1..]);

        var keys = SystemCommandResults.All
            .SelectMany(static c => new[] { SystemCommandResults.TitleKey(c), SystemCommandResults.KeywordsKey(c) })
            .Concat(SystemCommandResults.All.Select(static c => SystemCommandResults.RunAction(c).ConfirmationKey).OfType<string>()
                .SelectMany(static k => new[] { k, SystemCommandResults.ConfirmationDetailsKey(k) }))
            .Append("Source")
            .Append("Description");
        Assert.All(keys, key =>
        {
            Assert.True(strings.TryGetValue(key, out var texts), $"missing string {key}");
            Assert.All(texts!, text => Assert.False(string.IsNullOrWhiteSpace(text), $"empty translation of {key}"));
        });
    }

    // The action panel shows a glyph in front of every action; one without looks broken next to the others.
    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(SystemCommandResults.All.Select(SystemCommandResults.RunAction), static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));
}
