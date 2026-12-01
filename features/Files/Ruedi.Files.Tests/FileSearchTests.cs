using Ruedi.Core.Actions;
using Ruedi.Files.Core;

namespace Ruedi.Files.Tests;

public class FileSearchTests
{
    // ----- The index query -----

    [Fact]
    public void Query_MatchesTheStartOfWordsInTheFileName_RankedByTheIndex()
    {
        Assert.Equal(
            "SELECT TOP 40 System.ItemUrl, System.ItemNameDisplay, System.ItemFolderPathDisplay, System.FileAttributes FROM SYSTEMINDEX " +
            "WHERE SCOPE='file:' AND CONTAINS(System.FileName, '\"bud*\"') AND CONTAINS(System.FileName, '\"26*\"') " +
            "ORDER BY System.Search.Rank DESC",
            FileSearch.Query("  bud   26 "));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"'*?")] // nothing left after making it safe
    public void Query_IsNull_WhenThereIsNothingToSearchFor(string text) => Assert.Null(FileSearch.Query(text));

    [Theory]
    [InlineData("it's", "its")]               // the SQL string delimiter would end the string
    [InlineData("\"report\"", "report")]      // quotes would end the CONTAINS phrase
    [InlineData("a*b?c", "abc")]               // wildcards are ours to add
    [InlineData("Ölmühle", "Ölmühle")]         // everything else stays
    public void Words_DropWhatWouldChangeTheQuery(string text, string word) => Assert.Equal([word], FileSearch.Words(text));

    [Fact]
    public void Query_CannotBeBrokenOutOf()
    {
        var text = "x') OR (1=1 --";
        var sql = FileSearch.Query(text)!;
        // The only single quotes are Ruedi's own: SCOPE='file:' and one pair around each word's phrase.
        Assert.Equal(2 + (2 * FileSearch.Words(text).Count), sql.Count(static c => c == '\''));
        Assert.DoesNotContain("x')", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Query_ShowsAtMostAFewDozen() => Assert.StartsWith("SELECT TOP 40 ", FileSearch.Query("a"), StringComparison.Ordinal);

    // ----- Rows and results -----

    [Fact]
    public void Row_BecomesAResult_ByRealPath_ShownAsExplorerShowsIt()
    {
        // As the index returns it on a German Windows: real path in the URL, translated names for display.
        var item = FileSearch.ToItem(
            "file:C:/ProgramData/Microsoft/Windows/Start Menu/Programs/System Tools/Task Manager.lnk",
            "Task-Manager.lnk",
            @"C:\ProgramData\Microsoft\Windows\Startmenü\Programme\Windows-System",
            0x20)!;
        var result = FileSearch.ToResult(item);

        const string path = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\System Tools\Task Manager.lnk";
        Assert.Equal("files", result.ProviderId);
        Assert.Equal("files:" + path, result.Id);
        Assert.Equal(path, item.Path);
        Assert.Equal("Task-Manager.lnk", result.Title);
        Assert.Equal(@"C:\ProgramData\Microsoft\Windows\Startmenü\Programme\Windows-System", result.Subtitle);
        Assert.Equal(path, result.IconKey);
        Assert.True(result.CanBeFavorite);
        Assert.False(item.IsFolder);
    }

    [Fact]
    public void Row_WithoutDisplayNames_IsNamedFromItsPath()
    {
        var item = FileSearch.ToItem("file:C:/Users/me/Budget 2026.xlsx", null, null, null)!;
        Assert.Equal(("Budget 2026.xlsx", @"C:\Users\me"), (item.Name, item.Folder));
    }

    [Theory]
    [InlineData("file:C:/Users/me/a b.txt", @"C:\Users\me\a b.txt")]
    [InlineData("FILE:D:/", @"D:\")]
    [InlineData("file://server/share/x.docx", @"\\server\share\x.docx")]
    [InlineData("mapi://{S-1-5}/Inbox", null)] // mail and other non-file items
    [InlineData("file:", null)]
    [InlineData(null, null)]
    public void PathOf_TheIndexUrl(string? url, string? path) => Assert.Equal(path, FileSearch.PathOf(url));

    [Theory]
    [InlineData(0x10u, true)]
    [InlineData(0x30u, true)]   // directory + archive
    [InlineData(0x20u, false)]
    [InlineData(null, false)]  // the index doesn't know: treat as a file
    public void Folders_AreTold_ByTheirAttributes(uint? attributes, bool isFolder) =>
        Assert.Equal(isFolder, FileSearch.ToItem("file:C:/Projects", null, null, attributes)!.IsFolder);

    [Theory]
    [InlineData(@"C:\Projects\Ruedi", "Ruedi", @"C:\Projects")]
    [InlineData(@"C:\Projects\Ruedi\", "Ruedi", @"C:\Projects")]
    [InlineData(@"D:\", @"D:\", "")]
    public void NameAndFolder_FromThePath(string path, string name, string folder)
    {
        var item = FileItem.FromPath(path, isFolder: true);
        Assert.Equal(name, item.Name);
        Assert.Equal(folder, item.Folder);
    }

    // ----- Actions -----

    [Fact]
    public void Enter_Opens_TheOthersShowCopy_LikeForApps()
    {
        Assert.Equal(FileActions.Open, FileActions.All[0]);
        Assert.Equal(ActionEffect.Opens, FileActions.Open.Effect);
        Assert.Equal(ActionEffect.Opens, FileActions.ShowInExplorer.Effect);
        var item = FileItem.FromPath(@"C:\a\b.txt", isFolder: false);
        Assert.Equal(@"C:\a\b.txt", FileActions.TextFor(item, FileActions.CopyPath));
        Assert.Equal("b.txt", FileActions.TextFor(item, FileActions.CopyName));
        Assert.Null(FileActions.TextFor(item, FileActions.Open));
    }

    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All(FileActions.All, static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));

    [Fact]
    public void Texts_ExistInEveryLanguage()
    {
        var strings = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Strings.txt"))
            .Where(static line => line.Length > 0 && !line.StartsWith('#'))
            .Select(static line => line.Split('|'))
            .ToDictionary(static parts => parts[0], static parts => parts[1..]);

        Assert.All(
            FileActions.All.Select(static a => a.TitleKey)
                .Append("Source").Append("Description").Append("Scope_Title").Append("Scope_Placeholder").Append("Scope_Keywords"),
            key =>
            {
                Assert.True(strings.TryGetValue(key, out var texts), $"missing string {key}");
                Assert.All(texts!, text => Assert.False(string.IsNullOrWhiteSpace(text), $"empty translation of {key}"));
            });
    }
}
