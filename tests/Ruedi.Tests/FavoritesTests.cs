using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;

namespace Ruedi.Tests;

public class FavoritesTests
{
    private static readonly string[] Apps =
    [
        "Visual Studio Code",
        "Visual Studio 2026",
        "Notepad",
        "Calculator",
        "Code Writer",
        "Spotify",
    ];

    private static List<string> Search(string query, params string[] favorites) =>
        SearchRanking.Filter(Apps, query, static s => s, s => favorites.Contains(s));

    [Fact]
    public void EmptyQuery_ListsFavoritesFirst_ThenEverythingElse_EachAlphabetically()
    {
        Assert.Equal(
            ["Spotify", "Visual Studio Code", "Calculator", "Code Writer", "Notepad", "Visual Studio 2026"],
            Search(" ", "Visual Studio Code", "Spotify"));
    }

    [Fact]
    public void Query_FavoriteBeatsBetterMatchingNonFavorite()
    {
        // "Code Writer" is a prefix match and would normally win; the favorite comes first anyway.
        var result = Search("code", "Visual Studio Code");
        Assert.Equal(["Visual Studio Code", "Code Writer"], result);
    }

    [Fact]
    public void Query_FavoritesAreRankedAmongThemselves()
    {
        var result = Search("code", "Visual Studio Code", "Code Writer");
        Assert.Equal(["Code Writer", "Visual Studio Code"], result);
    }

    [Fact]
    public void Query_NonMatchingFavoritesAreNotShown()
    {
        Assert.DoesNotContain("Spotify", Search("note", "Spotify"));
    }

    [Fact]
    public void Sections_EmptyQuery_AllFavoritesThenAllOtherApps()
    {
        var (favorites, others) = Sections(" ", "Visual Studio Code", "Spotify");
        Assert.Equal(["Spotify", "Visual Studio Code"], favorites);
        Assert.Equal(["Calculator", "Code Writer", "Notepad", "Visual Studio 2026"], others);
    }

    [Fact]
    public void Sections_Query_MatchingFavoritesThenOtherMatches()
    {
        var (favorites, others) = Sections("code", "Visual Studio Code", "Spotify");
        Assert.Equal(["Visual Studio Code"], favorites);
        Assert.Equal(["Code Writer"], others);
    }

    [Fact]
    public void Sections_NoFavoriteMatches_FavoritesSectionIsEmpty()
    {
        var (favorites, others) = Sections("note", "Visual Studio Code", "Spotify");
        Assert.Empty(favorites);
        Assert.Equal(["Notepad"], others);
    }

    [Fact]
    public void Sections_OnlyFavoritesMatch_OtherSectionIsEmpty()
    {
        var (favorites, others) = Sections("spot", "Spotify");
        Assert.Equal(["Spotify"], favorites);
        Assert.Empty(others);
    }

    private static (List<string> Favorites, List<string> Others) Sections(string query, params string[] favoriteNames) =>
        SearchRanking.SplitFavorites(Search(query, favoriteNames), s => favoriteNames.Contains(s));

    [Fact]
    public void NoFavorites_KeepsPreviousBehavior()
    {
        Assert.Equal(SearchRanking.Filter(Apps, "vis", static s => s), Search("vis"));
    }

    [Fact]
    public void ToggleFavorite_AddsAndRemoves_CaseInsensitively()
    {
        var settings = new LauncherSettings();
        Assert.True(settings.ToggleFavorite("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App"));
        Assert.True(settings.IsFavorite("microsoft.windowscalculator_8wekyb3d8bbwe!app"));
        Assert.False(settings.ToggleFavorite("MICROSOFT.WINDOWSCALCULATOR_8WEKYB3D8BBWE!APP"));
        Assert.Empty(settings.Favorites);
    }

    [Fact]
    public void Favorites_RoundTripThroughSettingsFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            Assert.Empty(store.Load().Favorites);

            var settings = new LauncherSettings();
            settings.ToggleFavorite("Microsoft.VisualStudioCode");
            settings.ToggleFavorite("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify");
            store.TrySave(settings);

            Assert.Equal(["Microsoft.VisualStudioCode", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"], store.Load().Favorites);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }

    [Fact]
    public void Reset_WritesDefaultsAndKeepsBackup()
    {
        var dir = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));
        try
        {
            var store = new SettingsStore(Path.Combine(dir, "settings.json"));
            var settings = store.Load();
            settings.ToggleFavorite("Microsoft.VisualStudioCode");
            settings.Theme = AppTheme.Dark;
            store.TrySave(settings);

            Assert.True(store.TryReset());

            var reset = store.Load();
            Assert.Empty(reset.Favorites);
            Assert.Equal(new LauncherSettings().Theme, reset.Theme);
            Assert.Equal(["Microsoft.VisualStudioCode"], new SettingsStore(store.BackupPath).Load().Favorites);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
    }
}
