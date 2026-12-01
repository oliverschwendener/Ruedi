using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Imaging;
using Ruedi.Core.Input;
using Ruedi.Core.Search;

namespace Ruedi.Tests;

/// <summary>
/// A provider that isn't apps (a fake bookmarks source) plugs into the launcher's generic pieces: result IDs,
/// action composition with favorites, keyboard shortcuts and the action policy.
/// </summary>
public class ProviderTests
{
    private sealed class FakeBookmarks : ISearchProvider
    {
        public static readonly ResultAction OpenInBrowser = new(
            "openInBrowser", "Action_OpenInBrowser", "", ActionEffect.Opens, new(HotkeyModifiers.None, 0x0D));

        public static readonly ResultAction CopyUrl = new(
            "copyUrl", "Action_CopyUrl", "", ActionEffect.Copies, new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

        private readonly SearchResult[] _all =
        [
            new("bookmarks", "https://learn.microsoft.com/", "Microsoft Learn") { Subtitle = "learn.microsoft.com", IconKey = "learn.microsoft.com" },
            new("bookmarks", "https://github.com/", "GitHub") { IconKey = "github.com" },
        ];

        public List<(SearchResult Result, ResultAction Action)> Ran { get; } = [];

        public string Id => "bookmarks";

        public string DisplayName => "Bookmarks";

        public string Description => "Bookmarks";

        public string Glyph => "";

        // Static data: never changes.
        public event EventHandler? ResultsChanged { add { } remove { } }

        public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<SearchResult>>(
                string.IsNullOrWhiteSpace(query) ? _all : SearchRanking.Filter(_all, query, static r => r.Title));

        public IReadOnlyList<ResultAction> GetActions(SearchResult result) => [OpenInBrowser, CopyUrl];

        public string GetActionTitle(ResultAction action) => action.TitleKey;

        public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
        {
            Ran.Add((result, action));
            return Task.FromResult(action.Effect == ActionEffect.Copies ? ActionOutcome.Copied : ActionOutcome.Launched);
        }

        public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
            Task.FromResult<IconPixels?>(new IconPixels(size, size, new byte[size * size * 4]));
    }

    private readonly FakeBookmarks _provider = new();

    [Fact]
    public async Task Results_AreNamespacedByProvider()
    {
        var results = await _provider.QueryAsync("git", CancellationToken.None);
        Assert.Equal(["bookmarks:https://github.com/"], results.Select(static r => r.Id));
    }

    [Fact]
    public void ResultIds_OfDifferentProviders_NeverCollide()
    {
        Assert.NotEqual(SearchResult.MakeId("apps", "x"), SearchResult.MakeId("bookmarks", "x"));
    }

    [Fact]
    public void Compose_AddsFavoriteToggle_AfterOpeningActions()
    {
        Assert.Equal(
            [FakeBookmarks.OpenInBrowser, LauncherActions.AddToFavorites, FakeBookmarks.CopyUrl, LauncherActions.Hide],
            LauncherActions.Compose([FakeBookmarks.OpenInBrowser, FakeBookmarks.CopyUrl], isFavorite: false));
    }

    [Fact]
    public void Compose_KeepsPrimaryActionFirst_EvenIfItOnlyCopies()
    {
        Assert.Equal(
            [FakeBookmarks.CopyUrl, LauncherActions.RemoveFromFavorites, LauncherActions.Hide],
            LauncherActions.Compose([FakeBookmarks.CopyUrl], isFavorite: true));
    }

    [Fact]
    public void Compose_WithoutProviderActions_OffersOnlyTheLauncherActions()
    {
        Assert.Equal([LauncherActions.AddToFavorites, LauncherActions.Hide], LauncherActions.Compose([], isFavorite: false));
    }

    [Fact]
    public void Enter_RunsTheProvidersPrimaryAction()
    {
        var actions = LauncherActions.Compose(_provider.GetActions(null!), isFavorite: false);
        Assert.Equal(
            LauncherCommand.Run(FakeBookmarks.OpenInBrowser),
            LauncherKeyMap.ForSearchBox(new HotkeyGesture(HotkeyModifiers.None, 0x0D), () => actions));
    }

    [Fact]
    public void ProviderShortcuts_WorkFromTheSearchBox_AndFavoritesStillWork()
    {
        var actions = LauncherActions.Compose(_provider.GetActions(null!), isFavorite: false);
        Assert.Equal(
            LauncherCommand.Run(FakeBookmarks.CopyUrl),
            LauncherKeyMap.ForSearchBox(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'), () => actions));
        Assert.Equal(
            LauncherCommand.Run(LauncherActions.AddToFavorites),
            LauncherKeyMap.ForSearchBox(new HotkeyGesture(HotkeyModifiers.Control, 'D'), () => actions));
    }

    [Fact]
    public void Policy_FollowsTheDeclaredEffect()
    {
        Assert.True(ActionPolicy.HidesLauncherFirst(FakeBookmarks.OpenInBrowser));
        Assert.False(ActionPolicy.HidesLauncherFirst(FakeBookmarks.CopyUrl));
        Assert.False(ActionPolicy.IsFavoriteToggle(FakeBookmarks.CopyUrl));
    }

    [Fact]
    public void Policy_AsksFirst_OnlyForActionsWithAQuestion()
    {
        var delete = FakeBookmarks.OpenInBrowser with { Id = "delete", ConfirmationKey = "Confirm_Delete" };
        Assert.True(ActionPolicy.NeedsConfirmation(delete));
        Assert.False(ActionPolicy.NeedsConfirmation(FakeBookmarks.OpenInBrowser));
        Assert.False(ActionPolicy.NeedsConfirmation(LauncherActions.AddToFavorites));
    }

    [Fact]
    public void Confirmation_DefaultsToTheActionTitle() =>
        Assert.Equal(new ActionConfirmation("Action_CopyUrl"), ((ISearchProvider)_provider).GetConfirmation(FakeBookmarks.CopyUrl));

    [Fact]
    public async Task RunAction_IsHandedToTheProvider()
    {
        var result = (await _provider.QueryAsync("learn", CancellationToken.None))[0];
        var outcome = await _provider.RunActionAsync(result, FakeBookmarks.CopyUrl);
        Assert.Equal(ActionOutcome.Copied, outcome);
        Assert.Equal([(result, FakeBookmarks.CopyUrl)], _provider.Ran);
    }
}
