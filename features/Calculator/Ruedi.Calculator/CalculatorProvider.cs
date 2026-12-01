using System.Diagnostics;
using System.Globalization;
using Ruedi.Calculator.Core;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Platform;

namespace Ruedi.Calculator;

/// <summary>
/// Answers arithmetic typed into the search box ("12*7" → 84) with one result at the top of the list; Enter copies
/// the answer. See <see cref="Calculation"/> for what counts as a calculation. Numbers are read and written in the
/// user's format (<see cref="CultureInfo.CurrentCulture"/>).
/// </summary>
public sealed class CalculatorProvider : ISearchProvider, IDisposable
{
    // The Windows Calculator app; its icon is the answer's icon. Without it, the result shows the placeholder.
    private const string CalculatorApp = @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";

    private readonly StaWorker _sta = new("Ruedi.CalculatorIcon");

    public string Id => CalculatorResults.ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // Calculator

    // Answers depend on the query only.
    public event EventHandler? ResultsChanged { add { } remove { } }

    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SearchResult>>(CalculatorResults.Search(query, CultureInfo.CurrentCulture));

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        CalculatorResults.AnswerOf(result) is null ? [] : CalculatorActions.All;

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (CalculatorResults.AnswerOf(result) is not { } answer || CalculatorActions.TextFor(answer, action) is not { } text)
        {
            return Task.FromResult(ActionOutcome.Failed);
        }

        try
        {
            ClipboardText.Set(text);
            return Task.FromResult(ActionOutcome.Copied);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine($"Action {action.Id} failed: {ex}");
            return Task.FromResult(ActionOutcome.Failed);
        }
    }

    public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
        iconKey == CalculatorResults.IconKey
            ? _sta.InvokeAsync(() => ShellIcons.Get(CalculatorApp, size))
            : Task.FromResult<IconPixels?>(null);

    public void Dispose() => _sta.Dispose();
}
