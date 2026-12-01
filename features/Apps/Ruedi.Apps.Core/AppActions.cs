using System.Diagnostics.CodeAnalysis;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Apps.Core;

/// <summary>What is known about an entry of shell:AppsFolder.</summary>
/// <param name="Id">Parsing name in shell:AppsFolder (an AUMID, or a known-folder path for some classic apps).</param>
/// <param name="TargetPath">What a classic app's shortcut points to: a file path, a URL or a shell location.</param>
/// <param name="PackageFamilyName">Set for packaged (Store/MSIX) apps.</param>
public sealed record AppTarget(string Id, string Name, string? TargetPath, string? PackageFamilyName)
{
    public bool IsPackaged => !string.IsNullOrEmpty(PackageFamilyName);

    /// <summary>A real file-system path (not a URL or a "::{GUID}" shell location).</summary>
    [MemberNotNullWhen(true, nameof(TargetPath))]
    public bool HasFilePath =>
        !string.IsNullOrEmpty(TargetPath) &&
        Path.IsPathFullyQualified(TargetPath) &&
        !TargetPath.StartsWith("::", StringComparison.Ordinal);

    /// <summary>AUMIDs are worth copying; known-folder paths like "{GUID}\app.exe" are not app IDs.</summary>
    public bool HasAppId => !Id.Contains('\\', StringComparison.Ordinal);
}

/// <summary>How installed apps appear as search results.</summary>
public static class AppResults
{
    public const string ProviderId = "apps";

    /// <summary>The app's icon is looked up by its ID, so the icon key is the app ID.</summary>
    public static SearchResult ToResult(AppTarget app) =>
        new(ProviderId, app.Id, app.Name) { IconKey = app.Id, Data = app };

    public static AppTarget? TargetOf(SearchResult result) => result.Data as AppTarget;
}

/// <summary>The actions of an app result, and which apps get which.</summary>
public static class AppActions
{
    private const uint VkEnter = 0x0D;

    private static readonly HashSet<string> ElevatableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".msc", ".bat", ".cmd",
    };

    public static readonly ResultAction Open = new(
        "open", "Action_Open", "", ActionEffect.Opens, new(HotkeyModifiers.None, VkEnter)); // OpenInNewWindow

    public static readonly ResultAction RunAsAdministrator = new(
        "runAsAdministrator", "Action_RunAsAdministrator", "", ActionEffect.Opens,          // Shield
        new(HotkeyModifiers.Control | HotkeyModifiers.Shift, VkEnter));                             // as in Start

    public static readonly ResultAction ShowInExplorer = new(
        "showInExplorer", "Action_ShowInExplorer", "", ActionEffect.Opens,                   // FolderOpen
        new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'E'));

    public static readonly ResultAction ShowProperties = new(
        "showProperties", "Action_ShowProperties", "", ActionEffect.Opens,                   // Info
        new(HotkeyModifiers.Alt, VkEnter));                                                         // Windows' Properties key

    public static readonly ResultAction CopyName = new("copyName", "Action_CopyName", "", ActionEffect.Copies);

    public static readonly ResultAction CopyPath = new(
        "copyPath", "Action_CopyPath", "", ActionEffect.Copies, new(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

    public static readonly ResultAction CopyAppId = new("copyAppId", "Action_CopyAppId", "", ActionEffect.Copies);

    /// <summary>The actions that make sense for <paramref name="app"/>, in display order (favorites are added by the launcher).</summary>
    /// <param name="fileExists">File-system probe; injectable for tests.</param>
    public static IReadOnlyList<ResultAction> For(AppTarget app, Func<string, bool>? fileExists = null)
    {
        fileExists ??= File.Exists;
        var filePath = app.HasFilePath ? app.TargetPath : null;
        var existingFile = filePath is not null && fileExists(filePath) ? filePath : null;

        var actions = new List<ResultAction> { Open };

        if (existingFile is not null && ElevatableExtensions.Contains(Path.GetExtension(existingFile)))
        {
            actions.Add(RunAsAdministrator);
        }

        // Packaged apps get no settings action: Windows' ms-settings:appsfeatures-app URI ignores the
        // package parameter and always opens the *calling* app's page, so it would show Ruedi.
        if (existingFile is not null)
        {
            actions.Add(ShowInExplorer);
            actions.Add(ShowProperties);
        }

        actions.Add(CopyName);

        if (app.HasFilePath)
        {
            actions.Add(CopyPath);
        }

        if (app.HasAppId)
        {
            actions.Add(CopyAppId);
        }

        return actions;
    }
}
