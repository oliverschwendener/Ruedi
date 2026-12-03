using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Ruedi.ViewModels;

namespace Ruedi;

/// <summary>Picks how a feature's setting is drawn on its settings page, by the kind of setting.</summary>
public sealed partial class FeatureSettingTemplateSelector : DataTemplateSelector
{
    /// <summary>For a <see cref="ChecklistSettingViewModel"/>: an expander with a switch per option.</summary>
    public DataTemplate? Checklist { get; set; }

    /// <summary>
    /// For a <see cref="ChecklistSettingViewModel"/> whose options have a second switch: a card per option that
    /// expands to it.
    /// </summary>
    public DataTemplate? ChecklistWithSubSwitch { get; set; }

    /// <summary>For a <see cref="ChoiceSettingViewModel"/>: a card with a drop-down.</summary>
    public DataTemplate? Choice { get; set; }

    /// <summary>For a <see cref="SecretSettingViewModel"/>: a card with a password field and a "get one" link.</summary>
    public DataTemplate? Secret { get; set; }

    /// <summary>For a <see cref="ToggleSettingViewModel"/>: a card with a switch.</summary>
    public DataTemplate? Toggle { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        ToggleSettingViewModel => Toggle,
        ChecklistSettingViewModel { HasSubSwitch: true } => ChecklistWithSubSwitch,
        ChecklistSettingViewModel => Checklist,
        ChoiceSettingViewModel => Choice,
        SecretSettingViewModel => Secret,
        _ => null,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
