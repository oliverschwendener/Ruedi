using System.Globalization;
using Ruedi.Core.Actions;
using Ruedi.Core.Hotkeys;
using Ruedi.Core.Search;

namespace Ruedi.Conversions.Core;

/// <summary>Turns a query into the converter's result: at most one, the answer, at the top of the list.</summary>
public static class ConversionResults
{
    public const string ProviderId = "conversions";

    /// <summary>The only result's local ID; there's never more than one.</summary>
    public const string LocalId = "answer";

    public const string IconKey = "conversions";

    /// <summary>
    /// The answer to <paramref name="query"/> ("100000 m" for "100 km in m"), or nothing when it isn't a conversion.
    /// Like a calculation's answer it ranks above every title match and is never a favorite.
    /// </summary>
    public static List<SearchResult> Search(string query, CultureInfo culture)
    {
        if (string.IsNullOrWhiteSpace(query) || Conversion.Convert(query, culture) is not { } answer)
        {
            return [];
        }

        return
        [
            new SearchResult(ProviderId, LocalId, answer.Output)
            {
                Subtitle = answer.Input + " =",
                IconKey = IconKey,
                Data = answer,
                Score = SearchRanking.AnswerScore,
                CanBeFavorite = false,
            },
        ];
    }

    public static ConversionAnswer? AnswerOf(SearchResult result) => result.Data as ConversionAnswer;
}

/// <summary>The actions an answer gets; the first one runs on Enter.</summary>
public static class ConversionActions
{
    private const uint Enter = 0x0D;

    /// <summary>Copies the number alone ("100000"), ready to paste into a field or a spreadsheet.</summary>
    public static readonly ResultAction CopyValue = new(
        "copyValue", "Action_CopyValue", "", ActionEffect.Copies, new HotkeyGesture(HotkeyModifiers.None, Enter));

    /// <summary>Copies "100 km = 100000 m".</summary>
    public static readonly ResultAction CopyConversion = new(
        "copyConversion", "Action_CopyConversion", "", ActionEffect.Copies,
        new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Shift, 'C'));

    public static readonly IReadOnlyList<ResultAction> All = [CopyValue, CopyConversion];

    /// <summary>The text <paramref name="action"/> copies, or null if it isn't one of these.</summary>
    public static string? TextFor(ConversionAnswer answer, ResultAction action)
    {
        ArgumentNullException.ThrowIfNull(answer);
        return action == CopyValue ? answer.Value
            : action == CopyConversion ? answer.Text
            : null;
    }
}
