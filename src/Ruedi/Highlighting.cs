using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Ruedi.Core.Search;
using Windows.UI;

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

    // A light wash of the Windows accent color: readable on light and dark backgrounds, and like Windows' own search.
    private static Brush? s_brush;

    private static Brush HighlightBrush =>
        s_brush ??= new SolidColorBrush(
            Application.Current.Resources.TryGetValue("SystemAccentColor", out var accent) && accent is Color color
                ? Color.FromArgb(0x59, color.R, color.G, color.B)
                : Color.FromArgb(0x59, 0x00, 0x78, 0xD4));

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
