using Ruedi.Apps.Core;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;

namespace Ruedi.Apps.Tests;

public class AppActionsTests
{
    private static readonly Func<string, bool> Exists = static _ => true;
    private static readonly Func<string, bool> Missing = static _ => false;

    private static readonly AppTarget VsCode = new(
        "Microsoft.VisualStudioCode", "Visual Studio Code", @"C:\Users\me\AppData\Local\Programs\Microsoft VS Code\Code.exe", null);

    private static readonly AppTarget Calculator = new(
        "Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "Calculator", null, "Microsoft.WindowsCalculator_8wekyb3d8bbwe");

    /// <summary>What the action panel shows: the app's actions plus the launcher's favorite toggle.</summary>
    private static IReadOnlyList<ResultAction> Panel(AppTarget app, Func<string, bool> fileExists, bool isFavorite = false) =>
        LauncherActions.Compose(AppActions.For(app, fileExists), isFavorite);

    [Fact]
    public void ClassicExe_GetsAllFileActions_InDisplayOrder()
    {
        Assert.Equal(
            [
                AppActions.Open,
                AppActions.RunAsAdministrator,
                AppActions.ShowInExplorer,
                AppActions.ShowProperties,
                LauncherActions.AddToFavorites,
                AppActions.CopyName,
                AppActions.CopyPath,
                AppActions.CopyAppId,
                LauncherActions.Hide,
            ],
            Panel(VsCode, Exists));
    }

    [Fact]
    public void PackagedApp_GetsNoFileActions()
    {
        Assert.Equal(
            [AppActions.Open, LauncherActions.AddToFavorites, AppActions.CopyName, AppActions.CopyAppId, LauncherActions.Hide],
            Panel(Calculator, Exists));
    }

    [Fact]
    public void Document_CannotRunAsAdministrator()
    {
        var help = new AppTarget(@"{6D809377-6AF0-444B-8957-A3773F02200E}\7-Zip\7-zip.chm", "7-Zip Help", @"C:\Program Files\7-Zip\7-zip.chm", null);
        var actions = AppActions.For(help, fileExists: Exists);
        Assert.DoesNotContain(AppActions.RunAsAdministrator, actions);
        Assert.Contains(AppActions.ShowInExplorer, actions);
    }

    [Fact]
    public void KnownFolderId_IsNotOfferedAsAppId()
    {
        var ps = new AppTarget(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe", "Windows PowerShell",
            @"C:\WINDOWS\system32\WindowsPowerShell\v1.0\powershell.exe", null);
        Assert.DoesNotContain(AppActions.CopyAppId, AppActions.For(ps, fileExists: Exists));
    }

    [Theory]
    [InlineData("https://nodejs.org/")]
    [InlineData("::{52205FD8-5DFB-447D-801A-D0B52F2E83E1}")]
    public void NonFileTargets_GetNoFileActions(string target)
    {
        var app = new AppTarget("Some.App", "Some app", target, null);
        Assert.Equal([AppActions.Open, LauncherActions.AddToFavorites, AppActions.CopyName, AppActions.CopyAppId, LauncherActions.Hide], Panel(app, Exists));
    }

    [Fact]
    public void MissingFile_KeepsCopyPath_ButDropsExplorerAndAdmin()
    {
        var actions = AppActions.For(VsCode, fileExists: Missing);
        Assert.DoesNotContain(AppActions.ShowInExplorer, actions);
        Assert.DoesNotContain(AppActions.RunAsAdministrator, actions);
        Assert.Contains(AppActions.CopyPath, actions);
    }

    [Fact]
    public void MatchShortcut_FindsOnlyAvailableActions()
    {
        var ctrlShiftEnter = new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 0x0D);
        Assert.Equal(AppActions.RunAsAdministrator, LauncherActions.MatchShortcut(Panel(VsCode, Exists), ctrlShiftEnter));
        Assert.Null(LauncherActions.MatchShortcut(Panel(Calculator, Exists), ctrlShiftEnter));
    }

    [Fact]
    public void AltEnter_ShowsProperties_OnlyForFiles()
    {
        var altEnter = new HotkeyGesture(HotkeyModifiers.Alt, 0x0D);
        Assert.Equal(AppActions.ShowProperties, LauncherActions.MatchShortcut(Panel(VsCode, Exists), altEnter));
        Assert.Null(LauncherActions.MatchShortcut(Panel(Calculator, Exists), altEnter));
    }

    [Fact]
    public void ShortcutsAreUniquePerApp()
    {
        foreach (var app in new[] { VsCode, Calculator })
        {
            var gestures = Panel(app, Exists).Select(static a => a.Shortcut).Where(static g => g is not null).ToList();
            Assert.Equal(gestures.Count, gestures.Distinct().Count());
        }
    }

    [Fact]
    public void ActionIdsAreUniquePerApp()
    {
        var ids = Panel(VsCode, Exists).Select(static a => a.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void OpeningActionsOpen_CopyActionsCopy()
    {
        Assert.All([AppActions.Open, AppActions.RunAsAdministrator, AppActions.ShowInExplorer, AppActions.ShowProperties],
            static a => Assert.Equal(ActionEffect.Opens, a.Effect));
        Assert.All([AppActions.CopyName, AppActions.CopyPath, AppActions.CopyAppId],
            static a => Assert.Equal(ActionEffect.Copies, a.Effect));
    }

    [Fact]
    public void TogglePanel_IsCtrlK_AndDisplaysAsSuch()
    {
        Assert.Equal("Ctrl+K", LauncherActions.TogglePanel.ToString());
        Assert.Equal(["Ctrl", "Shift", "Enter"], AppActions.RunAsAdministrator.Shortcut!.Value.GetParts());
    }

    [Fact]
    public void AppResult_HasNamespacedId_AndCarriesTheApp()
    {
        var result = AppResults.ToResult(Calculator);
        Assert.Equal("apps:Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", result.Id);
        Assert.Equal("Calculator", result.Title);
        Assert.Equal(Calculator.Id, result.IconKey);
        Assert.Same(Calculator, AppResults.TargetOf(result));
    }

    [Fact]
    public void AppResults_AreEqual_WhenTheAppIsUnchanged()
    {
        // The launcher keeps a row (and its loaded icon) across refreshes when the result is equal.
        Assert.Equal(AppResults.ToResult(VsCode), AppResults.ToResult(VsCode with { }));
        Assert.NotEqual(AppResults.ToResult(VsCode), AppResults.ToResult(VsCode with { Name = "Code" }));
    }

    private static IReadOnlyList<ResultAction> ActionsOf(AppTarget app, bool isFavorite) =>
        LauncherActions.Compose(AppActions.For(app), isFavorite);

    [Fact]
    public void Actions_OfferAddOrRemove_DependingOnState()
    {
        var app = new AppTarget("Microsoft.VisualStudioCode", "Visual Studio Code", null, null);
        Assert.Contains(LauncherActions.AddToFavorites, ActionsOf(app, isFavorite: false));
        Assert.DoesNotContain(LauncherActions.RemoveFromFavorites, ActionsOf(app, isFavorite: false));
        Assert.Contains(LauncherActions.RemoveFromFavorites, ActionsOf(app, isFavorite: true));
        Assert.DoesNotContain(LauncherActions.AddToFavorites, ActionsOf(app, isFavorite: true));
    }

    [Fact]
    public void CtrlD_TogglesFavorite_InBothDirections()
    {
        var ctrlD = new HotkeyGesture(HotkeyModifiers.Control, 'D');
        var app = new AppTarget("Microsoft.VisualStudioCode", "Visual Studio Code", null, null);
        Assert.Equal(LauncherActions.AddToFavorites, LauncherActions.MatchShortcut(ActionsOf(app, isFavorite: false), ctrlD));
        Assert.Equal(LauncherActions.RemoveFromFavorites, LauncherActions.MatchShortcut(ActionsOf(app, isFavorite: true), ctrlD));
    }

    // The action panel shows a glyph in front of every action; one without looks broken next to the others.
    [Fact]
    public void EveryAction_HasAGlyph() =>
        Assert.All([AppActions.Open, AppActions.RunAsAdministrator, AppActions.ShowInExplorer, AppActions.ShowProperties, AppActions.CopyName, AppActions.CopyPath, AppActions.CopyAppId], static a => Assert.False(string.IsNullOrEmpty(a.Glyph), $"{a.Id} has no glyph"));
}
