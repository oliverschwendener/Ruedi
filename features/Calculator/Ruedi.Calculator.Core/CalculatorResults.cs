using System.Globalization;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Calculator.Core;

/// <summary>A calculation and its answer, as one result shows them.</summary>
/// <param name="Expression">What the user typed, trimmed: "12*7".</param>
/// <param name="Value">The formatted value: "84".</param>
public sealed record CalculatorAnswer(string Expression, string Value)
{
    /// <summary>"12*7 = 84": the calculation as a whole, for the clipboard.</summary>
    public string Calculation => $"{Expression} = {Value}";
}

/// <summary>Turns a query into the calculator's result: at most one, the answer, at the top of the list.</summary>
public static class CalculatorResults
{
    public const string ProviderId = "calculator";

    /// <summary>The only result's local ID; there's never more than one.</summary>
    public const string LocalId = "answer";

    public const string IconKey = "calculator";

    /// <summary>
    /// The answer to <paramref name="query"/>, or nothing when it isn't a calculation. The answer is the title and
    /// ranks above every title match (<see cref="SearchRanking.AnswerScore"/>); it's never a favorite, since it only
    /// exists for this query.
    /// </summary>
    public static List<SearchResult> Search(string query, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(query) || Calculation.Evaluate(query, culture) is not { } value)
        {
            return [];
        }

        var answer = new CalculatorAnswer(query.Trim(), Calculation.Format(value, culture));
        return
        [
            new SearchResult(ProviderId, LocalId, answer.Value)
            {
                Subtitle = answer.Expression + " =",
                IconKey = IconKey,
                Data = answer,
                Score = SearchRanking.AnswerScore,
                CanBeFavorite = false,
            },
        ];
    }

    public static CalculatorAnswer? AnswerOf(SearchResult result) => result.Data as CalculatorAnswer;
}

/// <summary>The actions an answer gets; the first one runs on Enter.</summary>
public static class CalculatorActions
{
    private const uint Enter = 0x0D;

    public static readonly ResultAction CopyAnswer = new(
        "copyAnswer", "Action_CopyAnswer", "", ActionEffect.Copies, new HotkeyGesture(HotkeyModifiers.None, Enter));

    /// <summary>Copies "12*7 = 84".</summary>
    public static readonly ResultAction CopyCalculation = new(
        "copyCalculation", "Action_CopyCalculation", "", ActionEffect.Copies,
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

    public static readonly IReadOnlyList<ResultAction> All = [CopyAnswer, CopyCalculation];

    /// <summary>The text <paramref name="action"/> copies, or null if it isn't one of these.</summary>
    public static string? TextFor(CalculatorAnswer answer, ResultAction action) =>
        action == CopyAnswer ? answer.Value
        : action == CopyCalculation ? answer.Calculation
        : null;
}
