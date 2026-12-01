namespace Ruedi.Tests;

/// <summary>The repository's own files, for tests that check rules spanning projects (references, strings).</summary>
internal static class RepositoryFiles
{
    /// <summary>The folder holding Ruedi.sln, found by walking up from the test's output folder.</summary>
    public static string Root { get; } = FindRoot();

    private static readonly string[] SourceFolders = ["src", "features", "tests"];

    /// <summary>Every file named <paramref name="pattern"/> under src/, features/ and tests/, without build output.</summary>
    public static IReadOnlyList<string> Find(string pattern) =>
        SourceFolders
            .Select(folder => Path.Combine(Root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories))
            .Where(path => !IsBuildOutput(path))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary><paramref name="path"/> relative to <see cref="Root"/>, with forward slashes (for messages).</summary>
    public static string Relative(string path) => Path.GetRelativePath(Root, path).Replace('\\', '/');

    private static bool IsBuildOutput(string path) =>
        Relative(path).Split('/').Any(part => part is "bin" or "obj");

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Ruedi.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException($"Ruedi.sln not found above {AppContext.BaseDirectory}.");
    }
}
