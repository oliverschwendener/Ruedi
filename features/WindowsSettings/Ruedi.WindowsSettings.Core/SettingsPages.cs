using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.WindowsSettings.Core;

/// <summary>The groups of the Settings app's sidebar; a page's subtitle in the result list.</summary>
public enum SettingsCategory
{
    /// <summary>A sidebar entry itself (e.g. "Personalization"): shown as part of "Settings".</summary>
    None,
    System,
    BluetoothDevices,
    Network,
    Personalization,
    Apps,
    Accounts,
    TimeLanguage,
    Gaming,
    Accessibility,
    Privacy,
    WindowsUpdate,
}

/// <summary>A page of the Windows Settings app, opened with its <c>ms-settings:</c> URI.</summary>
/// <param name="Id">
/// The page name in the URI ("bluetooth" for <c>ms-settings:bluetooth</c>). Stable: favorites store it.
/// </param>
public sealed record SettingsPage(string Id, SettingsCategory Category)
{
    /// <summary>
    /// The pages Ruedi finds, grouped like the Settings app. Adding one is a line here plus its title and keywords
    /// in the provider's Strings.txt (<see cref="TitleKey"/>, <see cref="KeywordsKey"/>).
    /// </summary>
    public static readonly IReadOnlyList<SettingsPage> All =
    [
        new("display", SettingsCategory.System),
        new("nightlight", SettingsCategory.System),
        new("sound", SettingsCategory.System),
        new("notifications", SettingsCategory.System),
        new("powersleep", SettingsCategory.System),
        new("batterysaver", SettingsCategory.System),
        new("storagesense", SettingsCategory.System),
        new("nearbysharing", SettingsCategory.System),
        new("multitasking", SettingsCategory.System),
        new("activation", SettingsCategory.System),
        new("troubleshoot", SettingsCategory.System),
        new("recovery", SettingsCategory.System),
        new("project", SettingsCategory.System),
        new("remotedesktop", SettingsCategory.System),
        new("clipboard", SettingsCategory.System),
        new("about", SettingsCategory.System),

        new("bluetooth", SettingsCategory.None),
        new("connecteddevices", SettingsCategory.BluetoothDevices),
        new("printers", SettingsCategory.BluetoothDevices),
        new("mousetouchpad", SettingsCategory.BluetoothDevices),
        new("devices-touchpad", SettingsCategory.BluetoothDevices),
        new("pen", SettingsCategory.BluetoothDevices),
        new("autoplay", SettingsCategory.BluetoothDevices),
        new("usb", SettingsCategory.BluetoothDevices),

        new("network-status", SettingsCategory.None),
        new("network-wifi", SettingsCategory.Network),
        new("network-ethernet", SettingsCategory.Network),
        new("network-vpn", SettingsCategory.Network),
        new("network-mobilehotspot", SettingsCategory.Network),
        new("network-airplanemode", SettingsCategory.Network),
        new("network-proxy", SettingsCategory.Network),
        new("network-advancedsettings", SettingsCategory.Network),

        new("personalization", SettingsCategory.None),
        new("personalization-background", SettingsCategory.Personalization),
        new("colors", SettingsCategory.Personalization),
        new("themes", SettingsCategory.Personalization),
        new("lockscreen", SettingsCategory.Personalization),
        new("personalization-start", SettingsCategory.Personalization),
        new("taskbar", SettingsCategory.Personalization),
        new("fonts", SettingsCategory.Personalization),

        new("appsfeatures", SettingsCategory.Apps),
        new("defaultapps", SettingsCategory.Apps),
        new("optionalfeatures", SettingsCategory.Apps),
        new("appsforwebsites", SettingsCategory.Apps),
        new("videoplayback", SettingsCategory.Apps),
        new("startupapps", SettingsCategory.Apps),

        new("yourinfo", SettingsCategory.Accounts),
        new("emailandaccounts", SettingsCategory.Accounts),
        new("signinoptions", SettingsCategory.Accounts),
        new("otherusers", SettingsCategory.Accounts),
        new("backup", SettingsCategory.Accounts),
        new("workplace", SettingsCategory.Accounts),

        new("dateandtime", SettingsCategory.TimeLanguage),
        new("regionlanguage", SettingsCategory.TimeLanguage),

        new("gaming-gamebar", SettingsCategory.Gaming),
        new("gaming-gamedvr", SettingsCategory.Gaming),
        new("gaming-gamemode", SettingsCategory.Gaming),

        new("easeofaccess", SettingsCategory.None),
        new("easeofaccess-display", SettingsCategory.Accessibility),
        new("easeofaccess-mousepointer", SettingsCategory.Accessibility),
        new("easeofaccess-magnifier", SettingsCategory.Accessibility),
        new("easeofaccess-highcontrast", SettingsCategory.Accessibility),
        new("easeofaccess-narrator", SettingsCategory.Accessibility),
        new("easeofaccess-closedcaptioning", SettingsCategory.Accessibility),
        new("easeofaccess-keyboard", SettingsCategory.Accessibility),

        new("privacy", SettingsCategory.None),
        new("windowsdefender", SettingsCategory.Privacy),
        new("findmydevice", SettingsCategory.Privacy),
        new("developers", SettingsCategory.Privacy),
        new("privacy-location", SettingsCategory.Privacy),
        new("privacy-webcam", SettingsCategory.Privacy),
        new("privacy-microphone", SettingsCategory.Privacy),

        new("windowsupdate", SettingsCategory.None),
        new("windowsupdate-history", SettingsCategory.WindowsUpdate),
        new("windowsupdate-options", SettingsCategory.WindowsUpdate),
        new("windowsinsider", SettingsCategory.WindowsUpdate),
    ];

    public string Uri => $"ms-settings:{Id}";

    /// <summary>String key of the page's title, as the Settings app names it.</summary>
    public string TitleKey => $"Page_{KeyName}";

    /// <summary>String key of other words for the page, comma-separated ("wifi, wlan, wireless").</summary>
    public string KeywordsKey => $"Keywords_{KeyName}";

    /// <summary>String key of <see cref="Category"/>'s name.</summary>
    public string CategoryKey => $"Category_{Category}";

    private string KeyName => Id.Replace('-', '_');
}

/// <summary>A <see cref="SettingsPage"/> with its texts in the user's language.</summary>
/// <param name="Category">The name of the page's group, shown as its subtitle.</param>
/// <param name="Keywords">Other words the page is found by (lowercase or not; matching ignores case).</param>
public sealed record LocalizedPage(SettingsPage Page, string Title, string Category, IReadOnlyList<string> Keywords);

/// <summary>Settings pages as search results.</summary>
public static class SettingsResults
{
    public const string ProviderId = "settings";

    /// <summary>Every result shows the Settings app's icon.</summary>
    public const string IconKey = "settings";

    /// <summary>All pages, alphabetical by title: what the list shows without a search term.</summary>
    public static List<SearchResult> FromPages(IEnumerable<LocalizedPage> pages) =>
        SearchRanking.Filter(pages.Select(ToResult), null, static r => r.Title);

    /// <summary>The page ID is the result ID, so a favorite survives a change of display language.</summary>
    public static SearchResult ToResult(LocalizedPage page) =>
        new(ProviderId, page.Page.Id, page.Title)
        {
            Subtitle = page.Category,
            IconKey = IconKey,
            Data = page,
            Keywords = page.Keywords,
        };

    public static LocalizedPage? PageOf(SearchResult result) => result.Data as LocalizedPage;

    /// <summary>
    /// Pages matching <paramref name="query"/> by title, then by keyword ("wifi" finds "Wi-Fi", "dark mode" finds
    /// "Colors"), like everything with a title and keywords (<see cref="TitleKeywordSearch"/>). An empty query returns
    /// everything, alphabetical.
    /// </summary>
    public static List<SearchResult> Search(IReadOnlyList<SearchResult> all, string query) =>
        TitleKeywordSearch.Search(all, query, static r => r.Title, static r => PageOf(r)?.Keywords ?? []);
}

/// <summary>The actions a settings page gets; the first one runs on Enter.</summary>
public static class SettingsActions
{
    private const uint Enter = 0x0D;

    public static readonly ResultAction Open = new(
        "open", "Action_Open", "", ActionEffect.Opens, new HotkeyGesture(HotkeyModifiers.None, Enter)); // OpenInNewWindow

    /// <summary>Copies the <c>ms-settings:</c> link, e.g. for a shortcut or a script.</summary>
    public static readonly ResultAction CopyLink = new(
        "copyLink", "Action_CopyLink", "", ActionEffect.Copies, // Copy
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

    public static readonly IReadOnlyList<ResultAction> All = [Open, CopyLink];

    /// <summary>Only <c>ms-settings:</c> links are opened: the shell would run anything else.</summary>
    public static bool IsOpenable(string uri) =>
        uri.StartsWith("ms-settings:", StringComparison.OrdinalIgnoreCase) && uri.Length > "ms-settings:".Length;
}
