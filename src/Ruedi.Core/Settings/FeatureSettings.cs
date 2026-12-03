using System.Text.Json.Nodes;

namespace Ruedi.Core.Settings;

/// <summary>
/// One feature's settings: its own object in <c>settings.json</c> (<c>"features": { "&lt;id&gt;": { … } }</c>), so
/// features can't overwrite each other. Every change is saved right away and announced through
/// <see cref="Changed"/>. Values that are missing or of the wrong type (a hand-edited file) read as the fallback.
/// </summary>
public sealed class FeatureSettings
{
    /// <summary>Reserved key of <see cref="IsEnabled"/>; features use other keys for their own settings.</summary>
    public const string EnabledKey = "enabled";

    private readonly JsonObject _values;
    private readonly Action _save;
    private readonly ISecretStore _secrets;

    /// <param name="values">The feature's object in the settings; changed in place.</param>
    /// <param name="save">Persists the whole settings file.</param>
    /// <param name="secrets">Where <see cref="SecretSetting"/>s are kept, never in the settings file; in memory if none.</param>
    public FeatureSettings(string featureId, JsonObject values, Action save, ISecretStore? secrets = null)
    {
        FeatureId = featureId;
        _values = values;
        _save = save;
        _secrets = secrets ?? new MemorySecretStore();
    }

    /// <summary>The provider ID (<see cref="Search.ISearchProvider.Id"/>) these settings belong to.</summary>
    public string FeatureId { get; }

    /// <summary>A setting changed; the argument is its key.</summary>
    public event EventHandler<string>? Changed;

    /// <summary>Whether the feature takes part in searches. On unless the user turned it off.</summary>
    public bool IsEnabled
    {
        get => GetBool(EnabledKey, true);
        set => SetBool(EnabledKey, value);
    }

    public bool GetBool(string key, bool fallback) =>
        _values[key] is JsonValue value && value.TryGetValue<bool>(out var result) ? result : fallback;

    public void SetBool(string key, bool value)
    {
        if (GetBool(key, !value) == value)
        {
            return;
        }

        _values[key] = JsonValue.Create(value);
        OnChanged(key);
    }

    /// <summary>The strings stored under <paramref name="key"/>; non-string entries are skipped.</summary>
    public IReadOnlyList<string> GetList(string key)
    {
        if (_values[key] is not JsonArray array)
        {
            return [];
        }

        var list = new List<string>(array.Count);
        foreach (var item in array)
        {
            if (item is JsonValue value && value.TryGetValue<string>(out var text))
            {
                list.Add(text);
            }
        }

        return list;
    }

    public void SetList(string key, IEnumerable<string> values)
    {
        var distinct = values.Distinct(StringComparer.Ordinal).ToList();
        if (GetList(key).SequenceEqual(distinct, StringComparer.Ordinal))
        {
            return;
        }

        _values[key] = new JsonArray([.. distinct.Select(static v => (JsonNode?)JsonValue.Create(v))]);
        OnChanged(key);
    }

    /// <summary>Whether a <see cref="ToggleSetting"/> is on: what the user chose, else its default.</summary>
    public bool IsOn(ToggleSetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        return GetBool(setting.Key, setting.DefaultValue);
    }

    /// <summary>Switches a <see cref="ToggleSetting"/>; the default isn't stored, so a changed default reaches users who never chose.</summary>
    public void SetOn(ToggleSetting setting, bool value)
    {
        ArgumentNullException.ThrowIfNull(setting);
        if (IsOn(setting) == value)
        {
            return;
        }

        if (value == setting.DefaultValue)
        {
            _values.Remove(setting.Key);
            OnChanged(setting.Key);
        }
        else
        {
            SetBool(setting.Key, value);
        }
    }

    /// <summary>Whether <paramref name="option"/> of a <see cref="ChecklistSetting"/> is checked.</summary>
    public bool IsChecked(ChecklistSetting setting, string option) =>
        !GetList(setting.Key).Contains(option, StringComparer.Ordinal);

    public void SetChecked(ChecklistSetting setting, string option, bool isChecked)
    {
        var otherUnchecked = GetList(setting.Key).Where(v => v != option);
        SetList(setting.Key, isChecked ? otherUnchecked : otherUnchecked.Append(option));
    }

    /// <summary>
    /// Whether the <see cref="ChecklistSetting.SubSwitch"/> of <paramref name="option"/> is on: what the user chose,
    /// else its default. Whether the option itself is checked is asked separately (<see cref="IsChecked"/>).
    /// </summary>
    public bool IsSubSwitchOn(ChecklistSetting setting, string option) => SubSwitchOn(setting).Contains(option, StringComparer.Ordinal);

    public void SetSubSwitchOn(ChecklistSetting setting, string option, bool isOn)
    {
        var on = SubSwitchOn(setting);
        if (on.Contains(option, StringComparer.Ordinal) == isOn)
        {
            return;
        }

        var key = setting.SubSwitch!.Key;
        var others = on.Where(o => o != option);
        // Stored as a list even when empty: a missing list means "the default", an empty one "on for none".
        _values[key] = new JsonArray([.. (isOn ? others.Append(option) : others).Select(static v => (JsonNode?)JsonValue.Create(v))]);
        OnChanged(key);
    }

    private IReadOnlyList<string> SubSwitchOn(ChecklistSetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        if (setting.SubSwitch is not { } sub)
        {
            throw new ArgumentException($"{setting.Key} has no sub switch", nameof(setting));
        }

        return _values[sub.Key] is JsonArray ? GetList(sub.Key) : sub.OnByDefault;
    }

    /// <summary>
    /// The selected option of a <see cref="ChoiceSetting"/>: the stored value if it's one of the options, else the
    /// default.
    /// </summary>
    public string GetChoice(ChoiceSetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        return _values[setting.Key] is JsonValue value
            && value.TryGetValue<string>(out var text)
            && setting.Options.Any(o => o.Value == text)
                ? text
                : setting.DefaultValue;
    }

    /// <summary>Selects an option; the default isn't stored, so a changed default reaches users who never chose.</summary>
    public void SetChoice(ChoiceSetting setting, string value)
    {
        ArgumentNullException.ThrowIfNull(setting);
        if (setting.Options.All(o => o.Value != value))
        {
            throw new ArgumentException($"{value} is no option of {setting.Key}", nameof(value));
        }

        if (value == setting.DefaultValue)
        {
            if (!_values.Remove(setting.Key))
            {
                return;
            }
        }
        else if (GetChoice(setting) == value)
        {
            return;
        }
        else
        {
            _values[setting.Key] = JsonValue.Create(value);
        }

        OnChanged(setting.Key);
    }

    /// <summary>The secret (an API key, …) of <paramref name="setting"/>, or null when the user hasn't entered one.</summary>
    public string? GetSecret(SecretSetting setting)
    {
        ArgumentNullException.ThrowIfNull(setting);
        return _secrets.Read(SecretName(setting)) is { Length: > 0 } secret ? secret : null;
    }

    /// <summary>Stores the secret of <paramref name="setting"/>; empty or null removes it.</summary>
    public void SetSecret(SecretSetting setting, string? value)
    {
        ArgumentNullException.ThrowIfNull(setting);
        var secret = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        if (GetSecret(setting) == secret)
        {
            return;
        }

        _secrets.Write(SecretName(setting), secret);
        Changed?.Invoke(this, setting.Key); // nothing in the settings file changed
    }

    /// <summary>"translator.apiKey": unique across features.</summary>
    private string SecretName(SecretSetting setting) => $"{FeatureId}.{setting.Key}";

    private void OnChanged(string key)
    {
        _save();
        Changed?.Invoke(this, key);
    }

    private sealed class MemorySecretStore : ISecretStore
    {
        private readonly Dictionary<string, string> _secrets = new(StringComparer.Ordinal);

        public string? Read(string name) => _secrets.GetValueOrDefault(name);

        public void Write(string name, string? value)
        {
            if (value is null)
            {
                _secrets.Remove(name);
            }
            else
            {
                _secrets[name] = value;
            }
        }
    }
}

/// <summary>
/// Where secrets (API keys) live, outside the settings file: the app uses Windows' credential store
/// (Credential Manager), so a copied or shared settings.json never carries them.
/// </summary>
public interface ISecretStore
{
    /// <summary>The secret stored as <paramref name="name"/>, or null.</summary>
    string? Read(string name);

    /// <summary>Stores <paramref name="value"/> as <paramref name="name"/>; null removes it.</summary>
    void Write(string name, string? value);
}

/// <summary>
/// A secret the user enters on the feature's page, e.g. an API key: shown as a password field, stored in the
/// <see cref="ISecretStore"/>, not in the settings file.
/// </summary>
/// <param name="HelpUrl">Where to get one (e.g. the service's API key page), shown as a link; null for none.</param>
/// <param name="HelpText">The link's text.</param>
public sealed record SecretSetting(string Key, string Title, string Description, string? HelpUrl = null, string? HelpText = null)
    : FeatureSetting(Key, Title, Description);

/// <summary>
/// A setting a feature shows on its page in the settings window. The app draws it; the feature only describes it
/// (with localized texts) and reads its value from <see cref="FeatureSettings"/>.
/// </summary>
/// <param name="Key">Where the value is stored in the feature's settings; never <see cref="FeatureSettings.EnabledKey"/>.</param>
public abstract record FeatureSetting(string Key, string Title, string Description);

/// <summary>
/// A list of options the user checks or unchecks, e.g. which browsers to read. Every option is checked unless the
/// user unchecked it: the setting stores the unchecked options, so an option added later starts out checked.
/// </summary>
/// <param name="SubSwitch">A second switch under every option (null for none), e.g. per search engine "Suggest in main search".</param>
public sealed record ChecklistSetting(
    string Key, string Title, string Description, IReadOnlyList<SettingOption> Options, ChecklistSubSwitch? SubSwitch = null)
    : FeatureSetting(Key, Title, Description);

/// <summary>
/// A second switch under each option of a <see cref="ChecklistSetting"/>, about that option: shown below it, greyed
/// out while the option is unchecked. Unlike the options, it's off unless turned on: it stores the options it's on
/// for, and until the user switches any, it's on for <see cref="OnByDefault"/> only.
/// </summary>
/// <param name="Key">Where the options it's on for are stored; not the checklist's own key.</param>
/// <param name="Title">The switch's label under every option, e.g. "Suggest in main search". Localized.</param>
/// <param name="OnByDefault">The options it's on for until the user switches any.</param>
public sealed record ChecklistSubSwitch(string Key, string Title, IReadOnlyList<string> OnByDefault);

/// <summary>Something the user turns on or off, shown as a switch; read with <see cref="FeatureSettings.IsOn"/>.</summary>
/// <param name="DefaultValue">Whether it's on until the user switches it.</param>
public sealed record ToggleSetting(string Key, string Title, string Description, bool DefaultValue)
    : FeatureSetting(Key, Title, Description);

/// <summary>One option out of several, e.g. what bookmarks show as their icon.</summary>
/// <param name="DefaultValue">The option selected until the user picks another; one of <paramref name="Options"/>.</param>
public sealed record ChoiceSetting(
    string Key, string Title, string Description, IReadOnlyList<SettingOption> Options, string DefaultValue)
    : FeatureSetting(Key, Title, Description);

/// <param name="Value">Stored value; stable.</param>
/// <param name="Title">What the user sees.</param>
public sealed record SettingOption(string Value, string Title);
