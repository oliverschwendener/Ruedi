namespace Ruedi.Core.Search;

/// <summary>A run of characters in a text, e.g. the part of a title that matched the query.</summary>
public readonly record struct TextSpan(int Start, int Length)
{
    public int End => Start + Length;
}
