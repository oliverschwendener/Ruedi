using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Ruedi.Tests;

/// <summary>
/// Every project's Strings.txt (key|English|German) and the .resw files tools/Update-Strings.ps1 generates from it:
/// well-formed rows, the same placeholders in both languages, and generated files that are up to date.
/// </summary>
public partial class StringTableTests
{
    /// <summary>Each generated folder, the table column it comes from, and how that column is spelled there.</summary>
    private static readonly (string Folder, int Column, Func<string, string> Spell)[] Languages =
    [
        ("en-US", 1, static text => text),
        ("de", 2, static text => text),
        ("de-CH", 2, SwissSpelling),
    ];

    /// <summary>Swiss Standard German has no ß: "Schließen" → "Schliessen".</summary>
    private static string SwissSpelling(string text) =>
        text.Replace("ß", "ss", StringComparison.Ordinal).Replace("ẞ", "SS", StringComparison.Ordinal);

    /// <summary>Key shorthands of Update-Strings.ps1 for x:Uid attached properties.</summary>
    private static readonly (string Token, string Expansion)[] KeyTokens =
    [
        ("$A", "[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"),
        ("$T", "[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"),
    ];

    public static TheoryData<string> Tables() => [.. RepositoryFiles.Find("Strings.txt").Select(RepositoryFiles.Relative)];

    [Fact]
    public void TheAppAndEveryFeatureProvider_HaveAStringTable()
    {
        string[] expected =
        [
            "src/Ruedi/Strings.txt",
            .. ArchitectureTests.FeatureNames.Select(feature => $"features/{feature}/Ruedi.{feature}/Strings.txt"),
        ];
        Assert.All(expected, table => Assert.True(
            File.Exists(Path.Combine(RepositoryFiles.Root, table)), $"{table} is missing: every feature owns its strings."));
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void Rows_HaveAKeyAndBothLanguages_KeysAreUnique(string table)
    {
        var rows = Rows(table);
        Assert.NotEmpty(rows);
        Assert.All(rows, row =>
        {
            Assert.True(row.Length == 3, $"{table}: expected key|English|German, got '{string.Join('|', row)}'");
            Assert.All(row, cell => Assert.False(string.IsNullOrWhiteSpace(cell), $"{table}: empty cell in '{string.Join('|', row)}'"));
        });

        var duplicates = rows.GroupBy(row => row[0], StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key);
        Assert.Empty(duplicates);
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void English_AndGerman_UseTheSamePlaceholders(string table)
    {
        Assert.All(Rows(table).Where(row => row.Length == 3), row =>
            Assert.True(
                Placeholders(row[1]).SetEquals(Placeholders(row[2])),
                $"{table}: placeholders differ for {row[0]}: '{row[1]}' / '{row[2]}'"));
    }

    [Theory]
    [MemberData(nameof(Tables))]
    public void GeneratedResw_MatchesTheTable(string table)
    {
        var rows = Rows(table).Where(row => row.Length == 3).ToList();
        foreach (var (folder, column, spell) in Languages)
        {
            var resw = Path.Combine(Path.GetDirectoryName(Path.Combine(RepositoryFiles.Root, table))!, "Strings", folder, "Resources.resw");
            Assert.True(File.Exists(resw), $"{RepositoryFiles.Relative(resw)} is missing: run tools/Update-Strings.ps1");

            var expected = rows.Select(row => (Key: ExpandKey(row[0]), Value: spell(row[column]))).ToList();
            var actual = XDocument.Load(resw).Root!.Elements("data")
                .Select(data => (Key: (string?)data.Attribute("name") ?? "", Value: (string?)data.Element("value") ?? ""))
                .ToList();
            Assert.True(
                expected.SequenceEqual(actual),
                $"{RepositoryFiles.Relative(resw)} is out of date with {table}: run tools/Update-Strings.ps1");
        }
    }

    private static List<string[]> Rows(string table) =>
        [
            .. File.ReadAllLines(Path.Combine(RepositoryFiles.Root, table))
                .Where(line => line.Length > 0 && !line.StartsWith('#'))
                .Select(line => line.Split('|')),
        ];

    private static string ExpandKey(string key) =>
        KeyTokens.Aggregate(key, (expanded, token) => expanded.Replace(token.Token, token.Expansion, StringComparison.Ordinal));

    private static HashSet<string> Placeholders(string text) => [.. PlaceholderPattern().Matches(text).Select(m => m.Value)];

    [GeneratedRegex(@"\{\d+(:[^}]*)?\}")]
    private static partial Regex PlaceholderPattern();
}
