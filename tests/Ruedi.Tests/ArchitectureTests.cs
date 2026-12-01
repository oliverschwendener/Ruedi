using System.Xml.Linq;

namespace Ruedi.Tests;

/// <summary>
/// The project layout's rules (see README, "Layout"), checked so they can't erode: the core knows no feature, a
/// feature's pure logic knows only the core, and features never depend on each other.
/// </summary>
public class ArchitectureTests
{
    private const string CoreProject = "src/Ruedi.Core/Ruedi.Core.csproj";
    private const string PlatformProject = "src/Ruedi.Platform/Ruedi.Platform.csproj";
    private const string AppProject = "src/Ruedi/Ruedi.csproj";

    /// <summary>Every folder under features/: each is one feature with a provider, pure logic and tests.</summary>
    public static IReadOnlyList<string> FeatureNames { get; } =
        [.. Directory.GetDirectories(Path.Combine(RepositoryFiles.Root, "features")).Select(Path.GetFileName).OfType<string>().Order()];

    public static TheoryData<string> Features() => [.. FeatureNames];

    [Theory]
    [MemberData(nameof(Features))]
    public void EveryFeature_HasItsProvider_ItsPureLogic_AndItsTests(string feature)
    {
        Assert.All(
            new[] { $"Ruedi.{feature}", $"Ruedi.{feature}.Core", $"Ruedi.{feature}.Tests" },
            project => Assert.True(
                File.Exists(Path.Combine(RepositoryFiles.Root, "features", feature, project, $"{project}.csproj")),
                $"features/{feature}/{project}/{project}.csproj is missing (see README, \"Adding a search source\")."));
    }

    [Fact]
    public void Core_ReferencesNoProject_AndNoWindowsApi()
    {
        Assert.Empty(References(CoreProject));
        AssertPlainDotNet(CoreProject);
    }

    [Fact]
    public void Platform_ReferencesOnlyTheCore() => Assert.Equal([CoreProject], References(PlatformProject));

    [Theory]
    [MemberData(nameof(Features))]
    public void FeatureLogic_ReferencesOnlyTheCore_AndNoWindowsApi(string feature)
    {
        var project = $"features/{feature}/Ruedi.{feature}.Core/Ruedi.{feature}.Core.csproj";
        Assert.Equal([CoreProject], References(project));
        AssertPlainDotNet(project);
    }

    [Theory]
    [MemberData(nameof(Features))]
    public void FeatureProvider_ReferencesOnlyTheCore_ThePlatform_AndItsOwnLogic(string feature)
    {
        var project = $"features/{feature}/Ruedi.{feature}/Ruedi.{feature}.csproj";
        Assert.Equal(
            new[] { CoreProject, PlatformProject, $"features/{feature}/Ruedi.{feature}.Core/Ruedi.{feature}.Core.csproj" }.Order(),
            References(project));
    }

    [Theory]
    [MemberData(nameof(Features))]
    public void FeatureTests_TestOnlyTheFeaturesPureLogic(string feature)
    {
        var project = $"features/{feature}/Ruedi.{feature}.Tests/Ruedi.{feature}.Tests.csproj";
        Assert.Equal(
            new[] { CoreProject, $"features/{feature}/Ruedi.{feature}.Core/Ruedi.{feature}.Core.csproj" }.Order(),
            References(project));
    }

    [Theory]
    [MemberData(nameof(Features))]
    public void EveryFeature_IsRegisteredInTheApp(string feature) =>
        Assert.Contains($"features/{feature}/Ruedi.{feature}/Ruedi.{feature}.csproj", References(AppProject));

    [Fact]
    public void EveryProject_IsInTheSolution()
    {
        var solution = File.ReadAllText(Path.Combine(RepositoryFiles.Root, "Ruedi.sln")).Replace('\\', '/');
        Assert.All(
            RepositoryFiles.Find("*.csproj").Select(RepositoryFiles.Relative),
            project => Assert.Contains($"\"{project}\"", solution, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The projects <paramref name="project"/> references, as repository-relative paths, sorted.</summary>
    private static List<string> References(string project)
    {
        var path = Path.Combine(RepositoryFiles.Root, project);
        var folder = Path.GetDirectoryName(path)!;
        return
        [
            .. XDocument.Load(path).Descendants("ProjectReference")
                .Select(reference => (string?)reference.Attribute("Include"))
                .OfType<string>()
                .Select(include => RepositoryFiles.Relative(Path.GetFullPath(Path.Combine(folder, include))))
                .Order(),
        ];
    }

    /// <summary>Pure logic stays portable and testable: no Windows target, no WinUI, no interop.</summary>
    private static void AssertPlainDotNet(string project)
    {
        var document = XDocument.Load(Path.Combine(RepositoryFiles.Root, project));
        Assert.All(document.Descendants("TargetFramework"), framework => Assert.DoesNotContain("windows", framework.Value, StringComparison.OrdinalIgnoreCase));
        Assert.Empty(document.Descendants("Import"));
        Assert.Empty(document.Descendants("UseWinUI"));
        Assert.Empty(document.Descendants("AllowUnsafeBlocks"));
        Assert.All(
            document.Descendants("PackageReference").Select(reference => (string?)reference.Attribute("Include") ?? ""),
            package => Assert.False(
                package.StartsWith("Microsoft.Windows", StringComparison.OrdinalIgnoreCase),
                $"{project} references {package}: pure logic stays free of Windows APIs."));
    }
}
