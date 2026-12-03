using CommunityToolkit.Mvvm.ComponentModel;
using Ruedi.Core.Search;
using Ruedi.Core.Settings;

namespace Ruedi.ViewModels;

/// <summary>
/// One feature's page in the settings window: the on/off switch every feature has, then the settings the feature
/// describes (<see cref="ISearchProvider.Settings"/>). Changes are saved right away.
/// </summary>
public sealed partial class FeatureSettingsViewModel : ObservableObject
{
    private readonly FeatureSettings _settings;

    internal FeatureSettingsViewModel(ISearchProvider provider, FeatureSettings settings)
    {
        _settings = settings;
        Id = provider.Id;
        Title = provider.DisplayName;
        Description = provider.Description;
        Glyph = provider.Glyph;
        IsEnabled = settings.IsEnabled;
        Settings = provider.Settings
            .Select<FeatureSetting, object?>(s => s switch
            {
                ChecklistSetting checklist => new ChecklistSettingViewModel(checklist, settings),
                ChoiceSetting choice => new ChoiceSettingViewModel(choice, settings),
                SecretSetting secret => new SecretSettingViewModel(secret, settings),
                ToggleSetting toggle => new ToggleSettingViewModel(toggle, settings),
                _ => null, // a kind of setting this version cant show
            })
            .OfType<object>()
            .ToList();
    }

    public string Id { get; }

    public string Title { get; }

    public string Description { get; }

    public string Glyph { get; }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    partial void OnIsEnabledChanged(bool value)
    {
        // Also runs for the initial value; writing only real changes keeps defaults out of the file.
        if (_settings.IsEnabled != value)
        {
            _settings.IsEnabled = value;
        }
    }

    /// <summary>
    /// The features settings in its order: <see cref="ChecklistSettingViewModel"/>s and
    /// <see cref="ChoiceSettingViewModel"/>s (the page picks a template per type).
    /// </summary>
    public IReadOnlyList<object> Settings { get; }
}

/// <summary>Something to turn on or off, shown as a switch.</summary>
public sealed partial class ToggleSettingViewModel : ObservableObject
{
    private readonly ToggleSetting _setting;
    private readonly FeatureSettings _settings;

    internal ToggleSettingViewModel(ToggleSetting setting, FeatureSettings settings)
    {
        _setting = setting;
        _settings = settings;
        IsOn = settings.IsOn(setting);
    }

    public string Title => _setting.Title;

    public string Description => _setting.Description;

    /// <summary>"Setting_<key>": a stable name for UI automation (the smoke test).</summary>
    public string AutomationId => "Setting_" + _setting.Key;

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    // Also runs for the initial value; SetOn stores only real changes.
    partial void OnIsOnChanged(bool value) => _settings.SetOn(_setting, value);
}

/// <summary>One option out of several, shown as a drop-down.</summary>
public sealed partial class ChoiceSettingViewModel : ObservableObject
{
    private readonly ChoiceSetting _setting;
    private readonly FeatureSettings _settings;

    internal ChoiceSettingViewModel(ChoiceSetting setting, FeatureSettings settings)
    {
        _setting = setting;
        _settings = settings;
        Options = setting.Options.Select(static o => o.Title).ToList();
        var selected = settings.GetChoice(setting);
        SelectedIndex = Math.Max(0, setting.Options.ToList().FindIndex(o => o.Value == selected));
    }

    public string Title => _setting.Title;

    public string Description => _setting.Description;

    /// <summary>"Setting_<key>": a stable name for UI automation (the smoke test).</summary>
    public string AutomationId => "Setting_" + _setting.Key;

    public IReadOnlyList<string> Options { get; }

    [ObservableProperty]
    public partial int SelectedIndex { get; set; }

    partial void OnSelectedIndexChanged(int value)
    {
        // Also runs for the initial value; SetChoice stores only real changes.
        if (value >= 0 && value < _setting.Options.Count)
        {
            _settings.SetChoice(_setting, _setting.Options[value].Value);
        }
    }
}

/// <summary>
/// A secret such as an API key: a password field, saved as it's typed to Windows' credential store (not the
/// settings file), with a link to where one is to be had.
/// </summary>
public sealed partial class SecretSettingViewModel : ObservableObject
{
    private readonly SecretSetting _setting;
    private readonly FeatureSettings _settings;

    internal SecretSettingViewModel(SecretSetting setting, FeatureSettings settings)
    {
        _setting = setting;
        _settings = settings;
        Secret = settings.GetSecret(setting) ?? string.Empty;
    }

    public string Title => _setting.Title;

    public string Description => _setting.Description;

    /// <summary>"Setting_<key>": a stable name for UI automation (the smoke test).</summary>
    public string AutomationId => "Setting_" + _setting.Key;

    public Uri? HelpUri => _setting.HelpUrl is { } url ? new Uri(url) : null;

    public string HelpText => _setting.HelpText ?? string.Empty;

    public Microsoft.UI.Xaml.Visibility HelpVisibility =>
        _setting.HelpUrl is null ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;

    [ObservableProperty]
    public partial string Secret { get; set; }

    // Also runs for the initial value; SetSecret stores only real changes.
    partial void OnSecretChanged(string value) => _settings.SetSecret(_setting, value);
}

public sealed class ChecklistSettingViewModel
{
    internal ChecklistSettingViewModel(ChecklistSetting setting, FeatureSettings settings)
    {
        Title = setting.Title;
        Description = setting.Description;
        Options = setting.Options.Select(o => new ChecklistOptionViewModel(setting, o, settings)).ToList();
        HasSubSwitch = setting.SubSwitch is not null;
    }

    public string Title { get; }

    public string Description { get; }

    public IReadOnlyList<ChecklistOptionViewModel> Options { get; }

    /// <summary>Whether every option has a second switch (<see cref="ChecklistSetting.SubSwitch"/>): drawn as a card per option.</summary>
    public bool HasSubSwitch { get; }
}

public sealed partial class ChecklistOptionViewModel : ObservableObject
{
    private readonly ChecklistSetting _setting;
    private readonly SettingOption _option;
    private readonly FeatureSettings _settings;

    internal ChecklistOptionViewModel(ChecklistSetting setting, SettingOption option, FeatureSettings settings)
    {
        _setting = setting;
        _option = option;
        _settings = settings;
        IsChecked = settings.IsChecked(setting, option.Value);
        IsSubSwitchOn = setting.SubSwitch is not null && settings.IsSubSwitchOn(setting, option.Value);
    }

    public string Title => _option.Title;

    [ObservableProperty]
    public partial bool IsChecked { get; set; }

    partial void OnIsCheckedChanged(bool value) => _settings.SetChecked(_setting, _option.Value, value);

    /// <summary>The label of the second switch under the option (<see cref="ChecklistSetting.SubSwitch"/>).</summary>
    public string SubSwitchTitle => _setting.SubSwitch?.Title ?? string.Empty;

    /// <summary>"Google: Suggest in main search": every option's switch has the same label, so screen readers get which one.</summary>
    public string SubSwitchAccessibleName => $"{Title}: {SubSwitchTitle}";

    /// <summary>"Setting_<key>_<option>": a stable name for UI automation (the smoke test).</summary>
    public string SubSwitchAutomationId => $"Setting_{_setting.SubSwitch?.Key}_{_option.Value}";

    /// <summary>Kept while the option is unchecked (the switch is only greyed out), so checking it again brings it back.</summary>
    [ObservableProperty]
    public partial bool IsSubSwitchOn { get; set; }

    partial void OnIsSubSwitchOnChanged(bool value)
    {
        // Also runs for the initial value; SetSubSwitchOn stores only real changes.
        if (_setting.SubSwitch is not null)
        {
            _settings.SetSubSwitchOn(_setting, _option.Value, value);
        }
    }
}
