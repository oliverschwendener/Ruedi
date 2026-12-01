using Ruedi.Platform;

namespace Ruedi.WebSearch;

/// <summary>This feature's strings (Strings.txt → Strings\&lt;lang&gt;\Resources.resw).</summary>
internal static class Strings
{
    private static readonly FeatureStrings Resources = new("Ruedi.WebSearch");

    public static string Get(string key) => Resources.Get(key);
}
