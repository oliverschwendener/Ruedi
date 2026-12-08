using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Input;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;
using Ruedi.Services;
using Windows.ApplicationModel;

namespace Ruedi.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly NativeHost _host;
    private bool _applyingStartup;

    private readonly IReadOnlyList<ISearchProvider> _providers;

    internal SettingsViewModel(SettingsService settings, NativeHost host, IReadOnlyList<ISearchProvider> providers)
    {
        _settings = settings;
        _host = host;
        _providers = providers;
        settings.HiddenChanged += OnHiddenChanged;
        Features = providers.Select(p => new FeatureSettingsViewModel(p, settings.Feature(p.Id))).ToList();
        LanguageIndex = (int)settings.Language;
        ThemeIndex = (int)settings.Theme;
        BackdropIndex = (int)settings.Backdrop;
        ResultSizeIndex = (int)settings.ResultSize;
        LayoutIndex = (int)settings.Layout;
        GroupingIndex = (int)settings.Grouping;
        HighlightMatches = settings.HighlightMatches;
        FuzzyMatchingIndex = (int)settings.FuzzyMatching;
        StartupDescription = Loc.Get("Startup_Description");
        StartupToggleEnabled = false;
        UpdateShortcut();
    }

    // ----- Search sources -----

    /// <summary>One page per search source, in registration order.</summary>
    public IReadOnlyList<FeatureSettingsViewModel> Features { get; }

    /// <summary>The source whose page is shown; null while "General" is.</summary>
    [ObservableProperty]
    public partial FeatureSettingsViewModel? SelectedFeature { get; set; }

    // ----- Hidden results -----

    /// <summary>What the user hid in the launcher, alphabetical; filled while the page is shown (<see cref="LoadHiddenAsync"/>).</summary>
    public ObservableCollection<HiddenResultViewModel> HiddenResults { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HiddenEmptyVisibility), nameof(HiddenListVisibility))]
    public partial bool HasHiddenResults { get; private set; }

    public Visibility HiddenEmptyVisibility => HasHiddenResults ? Visibility.Collapsed : Visibility.Visible;

    public Visibility HiddenListVisibility => HasHiddenResults ? Visibility.Visible : Visibility.Collapsed;

    private bool _hiddenPageShown;
    private int _hiddenLoad;

    /// <summary>
    /// Lists the hidden results, named by their sources: each source with hidden results is asked for its full list
    /// (no search term). Sources that are off are asked too, so their hidden results still have names.
    /// </summary>
    public async Task LoadHiddenAsync()
    {
        _hiddenPageShown = true;
        var load = ++_hiddenLoad;
        var ids = _settings.HiddenIds;
        var lists = new Dictionary<string, IReadOnlyList<SearchResult>?>(StringComparer.Ordinal);
        // Core.Search.HiddenResults: the class, not this view model's list of the same name.
        foreach (var providerId in Core.Search.HiddenResults.ProviderIds(ids))
        {
            lists[providerId] = await ListOfAsync(providerId);
        }

        if (load != _hiddenLoad)
        {
            return; // A newer load (something was hidden or shown meanwhile) took over.
        }

        HiddenResults.Clear();
        foreach (var result in Core.Search.HiddenResults.Resolve(ids, id => lists.GetValueOrDefault(id)))
        {
            HiddenResults.Add(new HiddenResultViewModel(result, SourceText(result), ShowAgain));
        }

        HasHiddenResults = HiddenResults.Count > 0;
    }

    /// <summary>The "Hidden results" page is no longer shown: no need to keep its list current.</summary>
    public void LeaveHidden() => _hiddenPageShown = false;

    /// <summary>The window closes: stop listening to the settings, which outlive it.</summary>
    public void Detach() => _settings.HiddenChanged -= OnHiddenChanged;

    private async Task<IReadOnlyList<SearchResult>?> ListOfAsync(string providerId)
    {
        if (_providers.FirstOrDefault(p => p.Id == providerId) is not { } provider)
        {
            return null;
        }

        // A source with searches of its own lists nothing without a search term; in the main search, only their
        // entries stand for it. Its own hidden results (files, …) show their IDs (a path is readable enough).
        if (provider.Scopes is { Count: > 0 } scopes)
        {
            return [.. scopes.Select(scope => ScopeEntries.EntryFor(provider, scope))];
        }

        try
        {
            return await provider.QueryAsync(string.Empty, CancellationToken.None);
        }
#pragma warning disable CA1031 // A failing source only means its hidden results show their IDs.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"Listing {providerId} for hidden results failed: {ex.Message}");
            return null;
        }
    }

    private string SourceText(HiddenResult result)
    {
        var name = _providers.FirstOrDefault(p => p.Id == result.ProviderId)?.DisplayName ?? result.ProviderId;
        return result.IsFound ? name : Loc.Format("Hidden_NotFound", name);
    }

    private void ShowAgain(HiddenResultViewModel row)
    {
        HiddenResults.Remove(row);
        HasHiddenResults = HiddenResults.Count > 0;
        _settings.Unhide(row.Result.Id); // Raises HiddenChanged; the row is already gone, so the reload changes nothing.
    }

    private void OnHiddenChanged(object? sender, EventArgs e)
    {
        if (_hiddenPageShown)
        {
            _ = LoadHiddenAsync();
        }
    }

    // ----- Activation shortcut -----

    /// <summary>The configured shortcut (from settings), split into keycaps.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> ShortcutParts { get; private set; }

    [ObservableProperty]
    public partial string ShortcutAutomationName { get; private set; }

    /// <summary>Shown when the configured shortcut couldn't be registered (another app owns it).</summary>
    [ObservableProperty]
    public partial bool IsShortcutUnavailable { get; private set; }

    [ObservableProperty]
    public partial string ShortcutUnavailableMessage { get; private set; }

    internal HotkeyGesture ConfiguredShortcut => _settings.Hotkey;

    internal void BeginShortcutEdit() => _host.SuspendHotkey();

    internal bool IsShortcutAvailable(HotkeyGesture gesture) => _host.IsHotkeyAvailable(gesture);

    /// <summary>Applies the dialog result: a new shortcut, or null to keep the current one.</summary>
    internal void EndShortcutEdit(HotkeyGesture? newShortcut)
    {
        if (newShortcut is { } gesture && _host.TryRegisterHotkey(gesture))
        {
            _settings.SetHotkey(gesture);
        }
        else
        {
            _host.ResumeHotkey();
        }

        UpdateShortcut();
    }

    private void UpdateShortcut()
    {
        var configured = _settings.Hotkey;
        ShortcutParts = Loc.KeyParts(configured);
        ShortcutAutomationName = Loc.Format("Shortcut_AutomationName", Loc.Shortcut(configured));
        IsShortcutUnavailable = _host.ActiveHotkey != configured;
        ShortcutUnavailableMessage = Loc.Format("Shortcut_UnavailableMessage", Loc.Shortcut(configured));
    }

    // ----- Start with Windows -----

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    [ObservableProperty]
    public partial bool StartupToggleEnabled { get; private set; }

    [ObservableProperty]
    public partial string StartupDescription { get; private set; }

    /// <summary>True when the user turned Ruedi off in Windows' Startup apps; only Windows can undo that.</summary>
    [ObservableProperty]
    public partial bool IsStartupDisabledByUser { get; private set; }

    public async Task LoadAsync() => ApplyStartupStatus(await StartupService.GetStatusAsync());

    async partial void OnStartWithWindowsChanged(bool value)
    {
        if (_applyingStartup)
        {
            return;
        }

        StartupToggleEnabled = false;
        ApplyStartupStatus(await StartupService.SetEnabledAsync(value));
    }

    private void ApplyStartupStatus(StartupStatus status)
    {
        _applyingStartup = true;
        try
        {
            StartWithWindows = status is StartupStatus.Enabled or StartupStatus.EnabledByPolicy;
            StartupToggleEnabled = status is StartupStatus.Enabled or StartupStatus.Disabled;
            IsStartupDisabledByUser = status == StartupStatus.DisabledByUser;
            StartupDescription = status switch
            {
                StartupStatus.DisabledByUser => Loc.Get("Startup_DisabledByUser"),
                StartupStatus.DisabledByPolicy or StartupStatus.EnabledByPolicy => Loc.Get("Startup_Policy"),
                StartupStatus.Unavailable => Loc.Get("Startup_Unavailable"),
                StartupStatus.Enabled or StartupStatus.Disabled => Loc.Get("Startup_Description"),
                _ => Loc.Get("Startup_Description"),
            };
        }
        finally
        {
            _applyingStartup = false;
        }
    }

    // ----- Language -----

    /// <summary>0 = Windows language, 1 = English, 2 = German, 3 = Swiss German (matches <see cref="AppLanguage"/>).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLanguageRestartNeeded))]
    public partial int LanguageIndex { get; set; }

    partial void OnLanguageIndexChanged(int value)
    {
        if (value is >= 0 and <= 3)
        {
            _settings.SetLanguage((AppLanguage)value);
        }
    }

    /// <summary>The chosen language differs from the one Ruedi started with: it shows after a restart.</summary>
    public bool IsLanguageRestartNeeded => _settings.Language != _settings.AppliedLanguage;

    // ----- Appearance -----

    /// <summary>0 = system, 1 = light, 2 = dark (matches <see cref="AppTheme"/>).</summary>
    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    partial void OnThemeIndexChanged(int value)
    {
        if (value is >= 0 and <= 2)
        {
            _settings.SetTheme((AppTheme)value);
        }
    }

    /// <summary>0 = Mica, 1 = Mica Alt, 2 = Acrylic, 3 = None (matches <see cref="WindowBackdrop"/>).</summary>
    [ObservableProperty]
    public partial int BackdropIndex { get; set; }

    partial void OnBackdropIndexChanged(int value)
    {
        if (value is >= 0 and <= 3)
        {
            _settings.SetBackdrop((WindowBackdrop)value);
        }
    }

    /// <summary>Whether results highlight the letters that matched the query.</summary>
    [ObservableProperty]
    public partial bool HighlightMatches { get; set; }

    partial void OnHighlightMatchesChanged(bool value) => _settings.SetHighlightMatches(value);

    /// <summary>0 = off, 1 = strict, 2 = loose (matches <see cref="FuzzyMatching"/>).</summary>
    [ObservableProperty]
    public partial int FuzzyMatchingIndex { get; set; }

    partial void OnFuzzyMatchingIndexChanged(int value)
    {
        if (value is >= 0 and <= 2)
        {
            _settings.SetFuzzyMatching((FuzzyMatching)value);
        }
    }

    /// <summary>0 = small, 1 = medium, 2 = large (matches <see cref="ResultSize"/>).</summary>
    [ObservableProperty]
    public partial int ResultSizeIndex { get; set; }

    partial void OnResultSizeIndexChanged(int value)
    {
        if (value is >= 0 and <= 2)
        {
            _settings.SetResultSize((ResultSize)value);
        }
    }

    /// <summary>0 = expanded, 1 = collapsed (matches <see cref="LauncherLayout"/>).</summary>
    [ObservableProperty]
    public partial int LayoutIndex { get; set; }

    partial void OnLayoutIndexChanged(int value)
    {
        if (value is >= 0 and <= 1)
        {
            _settings.SetLayout((LauncherLayout)value);
        }
    }

    /// <summary>0 = by search source, 1 = one list (matches <see cref="ResultGrouping"/>).</summary>
    [ObservableProperty]
    public partial int GroupingIndex { get; set; }

    partial void OnGroupingIndexChanged(int value)
    {
        if (value is >= 0 and <= 1)
        {
            _settings.SetGrouping((ResultGrouping)value);
        }
    }

    // ----- About -----

    public string VersionText { get; } = GetVersionText();

    public string SettingsFilePath => _settings.FilePath;

    // ----- Keyboard shortcuts -----

    /// <summary>
    /// The keys that work in the open launcher, one row each, built from the same gestures the launcher handles (see
    /// <see cref="LauncherKeyMap"/> and <see cref="LauncherActions"/>), so the keycaps match what the keys do.
    /// </summary>
    public IReadOnlyList<KeyboardShortcutRow> LauncherShortcuts { get; } =
    [
        Row("LauncherKey_Select", new(HotkeyModifiers.None, VkUp), new(HotkeyModifiers.None, VkDown)),
        Row("LauncherKey_Open", new HotkeyGesture(HotkeyModifiers.None, VkEnter)),
        Row("LauncherKey_Actions", LauncherActions.TogglePanel),
        Row("LauncherKey_Favorite", LauncherActions.AddToFavorites.Shortcut!.Value),
        Row("LauncherKey_Hide", LauncherActions.Hide.Shortcut!.Value),
        Row("LauncherKey_UndoHide", LauncherActions.UndoHide),
        Row("LauncherKey_TargetLanguage", LauncherActions.OpenScopeChoice),
        Row("LauncherKey_SourceLanguage", LauncherActions.OpenOtherScopeChoice),
        Row("LauncherKey_EditorRun", LauncherKeyMap.EditorRun),
        Row("LauncherKey_Back", new HotkeyGesture(HotkeyModifiers.None, VkBackspace)),
        Row("LauncherKey_Settings", new HotkeyGesture(HotkeyModifiers.Control, VkComma)),
        Row("LauncherKey_Close", new HotkeyGesture(HotkeyModifiers.None, VkEscape)),
    ];

    private const uint VkBackspace = 0x08;
    private const uint VkEnter = 0x0D;
    private const uint VkEscape = 0x1B;
    private const uint VkUp = 0x26;
    private const uint VkDown = 0x28;
    private const uint VkComma = 0xBC;

    /// <summary>A row whose keys are the caps of each gesture in turn (↑ ↓ shows two single keys, not a combination).</summary>
    private static KeyboardShortcutRow Row(string titleKey, params HotkeyGesture[] gestures)
    {
        var title = Loc.Get(titleKey);
        var keys = gestures.SelectMany(Loc.KeyParts).ToList();
        var spoken = string.Join(Loc.Get("LauncherKey_Or"), gestures.Select(Loc.Shortcut));
        return new KeyboardShortcutRow(title, keys, $"{title}: {spoken}");
    }

    private static string GetVersionText()
    {
        try
        {
            var v = Package.Current.Id.Version;
            return Loc.Format("About_Version", $"{v.Major}.{v.Minor}.{v.Build}");
        }
        catch (InvalidOperationException)
        {
            return Loc.Get("About_DevelopmentBuild");
        }
    }
}
