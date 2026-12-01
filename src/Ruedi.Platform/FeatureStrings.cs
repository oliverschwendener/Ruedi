using System.Globalization;
using Microsoft.Windows.ApplicationModel.Resources;

namespace Ruedi.Platform;

/// <summary>
/// A feature's own localized strings: the <c>Strings\&lt;lang&gt;\Resources.resw</c> files of its project, which the
/// app's resources.pri carries under "&lt;AssemblyName&gt;/Resources". Each feature keeps one instance.
/// </summary>
public sealed class FeatureStrings
{
    private readonly ResourceLoader _loader;

    /// <param name="assemblyName">The feature project's assembly name, e.g. "Ruedi.Apps".</param>
    public FeatureStrings(string assemblyName)
    {
        _loader = new ResourceLoader(ResourceLoader.GetDefaultResourceFilePath(), $"{assemblyName}/Resources");
    }

    /// <summary>The string for <paramref name="key"/> in the user's language; the key itself if it's missing.</summary>
    public string Get(string key)
    {
        try
        {
            var value = _loader.GetString(key);
            return string.IsNullOrEmpty(value) ? key : value;
        }
#pragma warning disable CA1031 // A missing string must never break the launcher; show the key instead.
        catch (Exception)
#pragma warning restore CA1031
        {
            return key;
        }
    }

    public string Format(string key, params object[] args) =>
        string.Format(CultureInfo.CurrentCulture, Get(key), args);
}
