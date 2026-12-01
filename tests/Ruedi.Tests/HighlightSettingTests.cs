using Ruedi.Core.Settings;

namespace Ruedi.Tests;

/// <summary>The "Highlight matches" setting: on unless the user turned it off.</summary>
public sealed class HighlightSettingTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "RuediTests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void IsOn_ByDefault() => Assert.True(new LauncherSettings().HighlightMatches);

    [Fact]
    public void IsOn_ForASettingsFileFromBeforeItExisted()
    {
        Directory.CreateDirectory(_folder);
        var path = Path.Combine(_folder, "settings.json");
        File.WriteAllText(path, """{ "hotkey": "Alt+Space", "resultSize": "Medium" }""");
        Assert.True(new SettingsStore(path).Load().HighlightMatches);
    }

    [Fact]
    public void Off_SurvivesSavingAndLoading()
    {
        var store = new SettingsStore(Path.Combine(_folder, "settings.json"));
        Assert.True(store.TrySave(new LauncherSettings { HighlightMatches = false }));
        Assert.False(store.Load().HighlightMatches);
    }
}
