using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Ruedi.Core.Search;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Ruedi;

/// <summary>
/// Marks parts of a TextBlock's text, e.g. what matched the query in a result's title:
/// <c>local:Highlighting.Spans="{x:Bind TitleHighlights, Mode=OneWay}"</c>. Positions count from the start of the
/// TextBlock's whole text (all its runs), so the highlighted text goes first.
/// </summary>
public static class Highlighting
{
    public static readonly DependencyProperty SpansProperty = DependencyProperty.RegisterAttached(
        "Spans", typeof(object), typeof(Highlighting), new PropertyMetadata(null, OnSpansChanged));

    public static object? GetSpans(TextBlock element) => element.GetValue(SpansProperty);

    public static void SetSpans(TextBlock element, object? value) => element.SetValue(SpansProperty, value);

    // Kept alive for its ColorValuesChanged event, which stops firing once the instance is collected.
    private static readonly UISettings s_uiSettings = new();

    // One brush for every highlighter: changing its color repaints all highlights already shown.
    private static SolidColorBrush? s_brush;

    /// <summary>
    /// A light wash of the Windows accent color: readable on light and dark backgrounds, and like Windows' own search.
    /// Follows the accent color when the user changes it in Windows Settings.
    /// </summary>
    private static SolidColorBrush HighlightBrush
    {
        get
        {
            if (s_brush is null)
            {
                var brush = new SolidColorBrush(AccentWash());
                var dispatcherQueue = DispatcherQueue.GetForCurrentThread();

                // Raised on a background thread; brushes belong to the UI thread.
                s_uiSettings.ColorValuesChanged += (_, _) => dispatcherQueue.TryEnqueue(() => brush.Color = AccentWash());
                s_brush = brush;
            }

            return s_brush;
        }
    }

    private static Color AccentWash()
    {
        var accent = s_uiSettings.GetColorValue(UIColorType.Accent);
        return Color.FromArgb(0x59, accent.R, accent.G, accent.B);
    }

    private static void OnSpansChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock text)
        {
            return;
        }

        text.TextHighlighters.Clear();
        if (e.NewValue is not IReadOnlyList<TextSpan> { Count: > 0 } spans)
        {
            return;
        }

        // The text keeps its own color; without one, the highlighter paints it in a low-contrast system color.
        var highlighter = new TextHighlighter { Background = HighlightBrush, Foreground = text.Foreground };
        foreach (var span in spans)
        {
            highlighter.Ranges.Add(new TextRange { StartIndex = span.Start, Length = span.Length });
        }

        text.TextHighlighters.Add(highlighter);
    }
}
