using System.Diagnostics;
using Ruedi.Colors.Core;
using Ruedi.Core.Actions;
using Ruedi.Core.Imaging;
using Ruedi.Core.Search;
using Ruedi.Platform;

namespace Ruedi.Colors;

/// <summary>
/// Converts a color typed into the search box ("#ff8800", "rgb(255 136 0)", "hsl(32, 100%, 50%)") into the other
/// notations: one result each for HEX, RGB, HSL, HSV and CMYK at the top of the list, with a swatch of the color as
/// icon. Enter copies the value. See <see cref="ColorParser"/> for what counts as a color.
/// </summary>
public sealed class ColorsProvider : ISearchProvider
{
    public string Id => ColorResults.ProviderId;

    public string DisplayName => Strings.Get("Source");

    public string Description => Strings.Get("Description");

    public string Glyph => ""; // Color

    // Answers depend on the query only.
    public event EventHandler? ResultsChanged { add { } remove { } }

    public Task<IReadOnlyList<SearchResult>> QueryAsync(string query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<SearchResult>>(ColorResults.Search(query));

    public IReadOnlyList<ResultAction> GetActions(SearchResult result) =>
        ColorResults.AnswerOf(result) is null ? [] : ColorActions.All;

    public string GetActionTitle(ResultAction action) => Strings.Get(action.TitleKey);

    public Task<ActionOutcome> RunActionAsync(SearchResult result, ResultAction action)
    {
        if (ColorResults.AnswerOf(result) is not { } answer || action != ColorActions.CopyValue)
        {
            return Task.FromResult(ActionOutcome.Failed);
        }

        try
        {
            ClipboardText.Set(answer.Value);
            return Task.FromResult(ActionOutcome.Copied);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            Debug.WriteLine($"Copying {answer.Value} failed: {ex}");
            return Task.FromResult(ActionOutcome.Failed);
        }
    }

    // Drawn, not loaded: cheap enough for the UI thread.
    public Task<IconPixels?> LoadIconAsync(string iconKey, int size, CancellationToken cancellationToken) =>
        Task.FromResult(Swatch.ColorOf(iconKey) is { } color ? Swatch.Render(color, size) : null);
}
