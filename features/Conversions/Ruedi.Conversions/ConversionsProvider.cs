using System.Diagnostics;
using System.Globalization;
using Ruedi.Conversions.Core;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Platform;

namespace Ruedi.Conversions;

/// <summary>
/// Answers unit conversions typed into the search box ("100 km in m" → 100000 m) with one result at the top of the
/// list; Enter copies the number. See <see cref="Conversion"/> for what it reads and <see cref="Units"/> for the units.
/// Numbers are read and written in the user's format (<see cref="CultureInfo.CurrentCulture"/>).
/// </summary>
public sealed class ConversionsProvider : ISearchProvider, IDisposable
{
    // The Windows Calculator app, which converts units too; its icon is the answer's icon.
    private const string CalculatorApp = @"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App";

    private readonly StaWorker _sta = new("Ruedi.ConversionsIcon");

    public string Id => ConversionResults.ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // Switch

    // Answers depend on the query only.
    public event EventHandler? ResultsChanged { add { } remove { } }

    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SearchResult>>(ConversionResults.Search(query, CultureInfo.CurrentCulture));

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        ConversionResults.AnswerOf(result) is null ? [] : ConversionActions.All;

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (ConversionResults.AnswerOf(result) is not { } answer || ConversionActions.TextFor(answer, action) is not { } text)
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
        iconKey == ConversionResults.IconKey
            ? _sta.InvokeAsync(() => ShellIcons.Get(CalculatorApp, size))
            : Task.FromResult<IconPixels?>(null);

    public void Dispose() => _sta.Dispose();
}
