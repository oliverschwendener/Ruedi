using Ruedi.Platform;

namespace Ruedi.Bookmarks;

/// <summary>This feature's strings (Strings.txt → Strings\&lt;lang&gt;\Resources.resw).</summary>
internal static class Strings
{
    private static readonly FeatureStrings Resources = new("Ruedi.Bookmarks");

    public static string Get(string key) => Resources.Get(key);
}
