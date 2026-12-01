using Ruedi.Core.Search;

namespace Ruedi.ViewModels;

/// <summary>
/// One of a scope's options (<see cref="ScopeChoice"/>) as a drop-down in the search header: a translation's source or
/// target language. Picking an option hands it to the launcher, which searches again with it.
/// </summary>
public sealed class ScopeChoiceViewModel
{
    private readonly Action<string, string> _pick;
    private int _index;

    /// <param name="pick">Called with the option's ID and the picked value.</param>
    public ScopeChoiceViewModel(ScopeChoice choice, Action<string, string> pick)
    {
        Id = choice.Id;
        Title = choice.Title;
        Values = [.. choice.Options.Select(static o => o.Value)];
        Options = [.. choice.Options.Select(static o => o.Title)];
        _index = choice.SelectedIndex;
        _pick = pick;
    }

    public string Id { get; }

    /// <summary>"Target language": the drop-down's name and tooltip.</summary>
    public string Title { get; }

    /// <summary>"ScopeChoice_target": stable for UI automation (the smoke test).</summary>
    public string AutomationId => "ScopeChoice_" + Id;

    /// <summary>The options' titles, in display order.</summary>
    public IReadOnlyList<string> Options { get; }

    private IReadOnlyList<string> Values { get; }

    /// <summary>The picked option; picking another one searches again with it.</summary>
    public int Index
    {
        get => _index;
        set
        {
            if (value < 0 || value >= Values.Count || value == _index)
            {
                return;
            }

            _index = value;
            _pick(Id, Values[value]);
        }
    }
}
