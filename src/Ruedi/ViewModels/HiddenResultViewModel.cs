using Ruedi.Core.Search;
using Ruedi.Services;

namespace Ruedi.ViewModels;

/// <summary>One row of the "Hidden results" settings page: what was hidden, from where, and a way back.</summary>
public sealed class HiddenResultViewModel
{
    private readonly Action<HiddenResultViewModel> _showAgain;

    internal HiddenResultViewModel(HiddenResult result, string source, Action<HiddenResultViewModel> showAgain)
    {
        Result = result;
        Source = source;
        _showAgain = showAgain;
    }

    public HiddenResult Result { get; }

    public string Title => Result.Title;

    /// <summary>The source's name ("Apps"); for one the source no longer has, that it's no longer found there.</summary>
    public string Source { get; }

    /// <summary>"Show again Visual Studio Code", for screen readers.</summary>
    public string ShowAgainAutomationName => Loc.Format("Hidden_ShowAgainAutomationName", Title);

    public void ShowAgain() => _showAgain(this);
}
