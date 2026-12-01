using System.Buffers;
using System.Runtime.CompilerServices;

namespace Ruedi.Core.Search;

/// <summary>
/// Ranks searchable items against a query using deterministic text matching.
/// Tiers (best first): exact, full-name prefix, word prefix, all-tokens word prefixes,
/// acronym, substring, fuzzy subsequence. Ties are broken alphabetically.
/// </summary>
/// <remarks>
/// Runs for every item on every keystroke, so the work that doesn't depend on the query is done once per name and
/// cached (<see cref="PreparedName"/>), the query is prepared once per pass (<see cref="PreparedQuery"/>), and names
/// that don't match allocate nothing.
/// </remarks>
public static class SearchRanking
{
    /// <summary>Above any title match: for a result that is the answer to the query itself (a calculation).</summary>
    public const int AnswerScore = 1100;
    public const int ExactScore = 1000;
    public const int PrefixScore = 900;
    public const int WordPrefixScore = 800;
    public const int TokensScore = 750;
    public const int AcronymScore = 700;
    public const int SubstringScore = 600;
    public const int FuzzyMaxScore = 499;
    public const int FuzzyMinScore = 100;
    private const int MaxFuzzyGapsPerChar = 3;

    // Strict fuzzy matching: a typo inside a word needs this many letters, and may spread this much wider.
    private const int MinTypoLength = 3;
    private const int MaxTypoSpread = 2;

    // Scratch space up to these sizes lives on the stack; larger (rare: a pasted paragraph) comes from a pool.
    private const int MaxStackPositions = 128;
    private const int MaxStackMemo = 1024;

    // Above this many (letter, word) states the word-start search is skipped (see StrictFuzzy): 4 MB of scratch.
    private const int MaxMemo = 4 * 1024 * 1024;

    /// <summary>The prepared form of every name scored so far, for as long as the name itself is alive.</summary>
    private static readonly ConditionalWeakTable<string, PreparedName> s_names = new();

    /// <summary>The query of the latest <see cref="Score(string, string)"/> on this thread: scoring a list repeats it.</summary>
    [ThreadStatic]
    private static PreparedQuery? t_lastQuery;

    /// <summary>
    /// How loosely titles match in their last tier, everywhere in Ruedi (the "Fuzzy matches" setting; the app sets it
    /// when it starts and when the setting changes). <see cref="FuzzyMatching.Strict"/> until then.
    /// </summary>
    public static FuzzyMatching Fuzziness { get; set; } = FuzzyMatching.Strict;

    /// <summary>
    /// Filters and orders <paramref name="items"/> by how well <paramref name="nameSelector"/> matches the query.
    /// An empty query returns every item in alphabetical order.
    /// Items for which <paramref name="isFavorite"/> is true come before all others (each group keeps its own order).
    /// </summary>
    public static List<T> Filter<T>(IEnumerable<T> items, string? query, Func<T, string> nameSelector, Func<T, bool>? isFavorite = null)
    {
        isFavorite ??= static _ => false;
        var prepared = new PreparedQuery(Normalize(query));
        if (prepared.Text.Length == 0)
        {
            return items
                .OrderByDescending(isFavorite)
                .ThenBy(nameSelector, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        var fuzziness = Fuzziness;
        var scored = new List<(T Item, bool Favorite, int Score, string Name)>();
        foreach (var item in items)
        {
            var name = nameSelector(item);
            var score = Score(prepared, Prepare(name), fuzziness);
            if (score > 0)
            {
                scored.Add((item, isFavorite(item), score, name));
            }
        }

        scored.Sort(static (a, b) =>
        {
            var c = b.Favorite.CompareTo(a.Favorite);
            if (c != 0)
            {
                return c;
            }

            c = b.Score.CompareTo(a.Score);
            return c != 0 ? c : StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name);
        });

        return scored.ConvertAll(static s => s.Item);
    }

    /// <summary>
    /// Splits a result list ordered by <see cref="Filter"/> into its favorites section and the rest.
    /// The favorites section is empty when no favorite matched, so the UI can leave it out entirely.
    /// </summary>
    public static (List<T> Favorites, List<T> Others) SplitFavorites<T>(IReadOnlyList<T> ordered, Func<T, bool> isFavorite)
    {
        var favorites = ordered.TakeWhile(isFavorite).ToList();
        var others = ordered.Skip(favorites.Count).ToList();
        return (favorites, others);
    }

    /// <summary>Returns a match score (higher is better), or 0 when the name does not match.</summary>
    public static int Score(string query, string name) => Score(query, name, Fuzziness);

    /// <summary>The score with an explicit <paramref name="fuzziness"/> instead of the setting.</summary>
    public static int Score(string query, string name, FuzzyMatching fuzziness) =>
        Score(PrepareQuery(query), Prepare(name), fuzziness);

    private static int Score(PreparedQuery query, PreparedName name, FuzzyMatching fuzziness)
    {
        var q = query.Text;
        var n = name.Normalized;
        if (q.Length == 0 || n.Length == 0)
        {
            return 0;
        }

        if (n == q)
        {
            return ExactScore;
        }

        if (n.StartsWith(q, StringComparison.Ordinal))
        {
            return PrefixScore;
        }

        var words = name.Words;

        // Prefix of a later word: earlier words rank higher.
        for (var i = 1; i < words.Length; i++)
        {
            if (words[i].Word.StartsWith(q, StringComparison.Ordinal))
            {
                return WordPrefixScore - Math.Min(i, 50);
            }
        }

        // Multi-token queries: every token is a prefix of a distinct word ("code vis").
        if (query.Tokens.Length > 1 && AllTokensMatchWords(query.Tokens, words))
        {
            return TokensScore;
        }

        // Acronym: "vsc" -> Visual Studio Code, "ps" -> PowerShell.
        if (q.Length > 1 && !query.HasSpace && name.Initials.StartsWith(q, StringComparison.Ordinal))
        {
            return AcronymScore;
        }

        var index = n.IndexOf(q, StringComparison.Ordinal);
        if (index >= 0)
        {
            return SubstringScore - Math.Min(index, 99);
        }

        var letters = query.Letters;
        if (letters.Length < 2 || fuzziness is not (FuzzyMatching.Strict or FuzzyMatching.Loose))
        {
            return 0;
        }

        int[]? rented = null;
        var positions = letters.Length <= MaxStackPositions
            ? stackalloc int[MaxStackPositions]
            : (rented = ArrayPool<int>.Shared.Rent(letters.Length));
        try
        {
            positions = positions[..letters.Length];
            if (!FuzzyPositions(letters, name, fuzziness, positions))
            {
                return 0;
            }

            var gaps = 0;
            for (var i = 1; i < positions.Length; i++)
            {
                gaps += positions[i] - positions[i - 1] - 1;
            }

            return Math.Max(FuzzyMinScore, FuzzyMaxScore - (gaps * 10));
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<int>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Where the <paramref name="letters"/> of the query (normalized, without spaces, at least two) are in the name for
    /// a fuzzy match under <paramref name="fuzziness"/>: written to <paramref name="positions"/>, one per letter.
    /// False when there is none.
    /// </summary>
    private static bool FuzzyPositions(string letters, PreparedName name, FuzzyMatching fuzziness, Span<int> positions)
    {
        switch (fuzziness)
        {
            case FuzzyMatching.Loose:
                return LooseFuzzy(letters, name.Lower, positions);
            case FuzzyMatching.Strict:
                return StrictFuzzy(letters, name.Words, positions);
            case FuzzyMatching.Off:
            default:
                return false;
        }
    }

    /// <summary>The letters in order anywhere; scattered matches ("calc" across a whole sentence) are noise.</summary>
    private static bool LooseFuzzy(string letters, string lower, Span<int> positions)
    {
        var count = 0;
        var gaps = 0;
        for (var i = 0; i < lower.Length && count < letters.Length; i++)
        {
            if (lower[i] == letters[count])
            {
                if (count > 0)
                {
                    gaps += i - positions[count - 1] - 1;
                }

                positions[count++] = i;
            }
        }

        return count == letters.Length && gaps <= MaxFuzzyGapsPerChar * letters.Length;
    }

    /// <summary>Pieces that each start a word (<see cref="WordPieces"/>), else a typo inside one word.</summary>
    private static bool StrictFuzzy(string letters, (string Word, int Start)[] words, Span<int> positions)
    {
        var size = (long)(letters.Length + 1) * (words.Length + 1);
        if (size > MaxMemo)
        {
            // Thousands of letters against thousands of words (pasted text): no sensible word-start match exists.
            return TypoInWord(letters, words, positions);
        }

        var memoSize = (int)size;
        bool[]? rented = null;
        var failed = memoSize <= MaxStackMemo
            ? stackalloc bool[MaxStackMemo]
            : (rented = ArrayPool<bool>.Shared.Rent(memoSize));
        try
        {
            failed = failed[..memoSize];
            failed.Clear();
            return WordPieces(letters, 0, words, 0, positions, failed) || TypoInWord(letters, words, positions);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<bool>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// The letters from <paramref name="from"/> on as pieces that each start a word, words in order:
    /// "vscode" → <b>V</b>isual <b>S</b>tudio <b>Code</b>. Longest pieces first. A piece's letters are consecutive,
    /// so their positions are written straight to <paramref name="positions"/> (a later success overwrites a dead end).
    /// <paramref name="failed"/> remembers which (letter, word) starts have no solution: without it, a long name
    /// whose words all start alike takes exponential time to reject.
    /// </summary>
    private static bool WordPieces(
        string letters, int from, (string Word, int Start)[] words, int firstWord, Span<int> positions, Span<bool> failed)
    {
        if (from == letters.Length)
        {
            return true;
        }

        var memo = (from * (words.Length + 1)) + firstWord;
        if (failed[memo])
        {
            return false;
        }

        for (var w = firstWord; w < words.Length; w++)
        {
            var (word, start) = words[w];
            for (var length = Math.Min(letters.Length - from, word.Length); length > 0; length--)
            {
                if (string.CompareOrdinal(word, 0, letters, from, length) == 0)
                {
                    for (var k = 0; k < length; k++)
                    {
                        positions[from + k] = start + k;
                    }

                    if (WordPieces(letters, from + length, words, w + 1, positions, failed))
                    {
                        return true;
                    }
                }
            }
        }

        failed[memo] = true;
        return false;
    }

    /// <summary>
    /// A typo inside one word: from <see cref="MinTypoLength"/> letters on, starting at the word's start, the letters
    /// in order within at most <see cref="MaxTypoSpread"/> more characters ("notepd" → Notepad).
    /// </summary>
    private static bool TypoInWord(string letters, (string Word, int Start)[] words, Span<int> positions)
    {
        if (letters.Length < MinTypoLength)
        {
            return false;
        }

        foreach (var (word, start) in words)
        {
            if (word[0] != letters[0])
            {
                continue;
            }

            var count = 0;
            for (var i = 0; i < word.Length && count < letters.Length; i++)
            {
                if (word[i] == letters[count])
                {
                    positions[count++] = i;
                }
            }

            if (count == letters.Length && positions[count - 1] + 1 <= letters.Length + MaxTypoSpread)
            {
                for (var k = 0; k < count; k++)
                {
                    positions[k] += start;
                }

                return true;
            }
        }

        return false;
    }

    private static bool AllTokensMatchWords(string[] tokens, (string Word, int Start)[] words)
    {
        bool[]? rented = null;
        var used = words.Length <= MaxStackPositions
            ? stackalloc bool[MaxStackPositions]
            : (rented = ArrayPool<bool>.Shared.Rent(words.Length));
        try
        {
            used = used[..words.Length];
            used.Clear();
            foreach (var token in tokens)
            {
                var found = false;
                for (var i = 0; i < words.Length; i++)
                {
                    if (!used[i] && words[i].Word.StartsWith(token, StringComparison.Ordinal))
                    {
                        used[i] = true;
                        found = true;
                        break;
                    }
                }

                if (!found)
                {
                    return false;
                }
            }

            return true;
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<bool>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Which characters of <paramref name="name"/> made it match <paramref name="query"/>, for highlighting: the same
    /// tiers as <see cref="Score(string, string)"/>, in the same order (exact or start, word starts, initials, part of
    /// a word, fuzzy). Empty when it doesn't match. Adjacent characters come as one span.
    /// </summary>
    public static IReadOnlyList<TextSpan> Highlights(string query, string name) => Highlights(query, name, Fuzziness);

    /// <summary>The highlights with an explicit <paramref name="fuzziness"/> instead of the setting.</summary>
    public static IReadOnlyList<TextSpan> Highlights(string query, string name, FuzzyMatching fuzziness)
    {
        var prepared = PrepareQuery(query);
        var preparedName = Prepare(name);
        if (Score(prepared, preparedName, fuzziness) == 0)
        {
            return [];
        }

        var q = prepared.Text;
        var lower = preparedName.Lower; // same length as name: invariant lowercasing maps each UTF-16 unit to one

        // Exact or start of the name.
        if (string.CompareOrdinal(lower, preparedName.LeadingSpaces, q, 0, q.Length) == 0)
        {
            return [new TextSpan(preparedName.LeadingSpaces, q.Length)];
        }

        // Every word of the query starts a (different) word of the name; one word is a later word's start.
        var words = preparedName.Words;
        var used = new bool[words.Length];
        var spans = new List<TextSpan>();
        foreach (var token in prepared.Tokens)
        {
            var index = -1;
            for (var i = 0; i < words.Length; i++)
            {
                if (!used[i] && words[i].Word.StartsWith(token, StringComparison.Ordinal))
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
            {
                spans.Clear();
                break;
            }

            used[index] = true;
            spans.Add(new TextSpan(words[index].Start, token.Length));
        }

        if (spans.Count > 0)
        {
            return Merge(spans);
        }

        // Initials: "vsc" → Visual Studio Code.
        if (q.Length > 1 && !prepared.HasSpace && preparedName.Initials.StartsWith(q, StringComparison.Ordinal))
        {
            return Merge([.. words.Take(q.Length).Select(static w => new TextSpan(w.Start, 1))]);
        }

        // Part of a word.
        var substring = lower.IndexOf(q, StringComparison.Ordinal);
        if (substring >= 0)
        {
            return [new TextSpan(substring, q.Length)];
        }

        // Fuzzy: the letters where the fuzzy match found them.
        var letters = prepared.Letters;
        var positions = new int[letters.Length];
        return letters.Length >= 2 && FuzzyPositions(letters, preparedName, fuzziness, positions)
            ? Merge([.. positions.Select(static p => new TextSpan(p, 1))])
            : [];
    }

    private static List<TextSpan> Merge(List<TextSpan> spans)
    {
        spans.Sort(static (a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<TextSpan>();
        foreach (var span in spans)
        {
            if (merged.Count > 0 && merged[^1].End >= span.Start)
            {
                merged[^1] = merged[^1] with { Length = Math.Max(merged[^1].End, span.End) - merged[^1].Start };
            }
            else
            {
                merged.Add(span);
            }
        }

        return merged;
    }

    /// <summary>Splits a display name into lowercase words on separators and camelCase boundaries.</summary>
    internal static List<string> SplitWords(string name) => [.. Prepare(name).Words.Select(static w => w.Word)];

    /// <summary>The words of <see cref="SplitWords"/>, each with where it starts in the name.</summary>
    private static (string Word, int Start)[] WordsWithPositions(string name)
    {
        var words = new List<(string Word, int Start)>();
        var current = new System.Text.StringBuilder();
        var start = 0;

        void Flush()
        {
            if (current.Length > 0)
            {
                words.Add((current.ToString().ToLowerInvariant(), start));
                current.Clear();
            }
        }

        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (!char.IsLetterOrDigit(c))
            {
                Flush();
                continue;
            }

            if (current.Length > 0)
            {
                var prev = name[i - 1];
                var camel = char.IsUpper(c) && char.IsLower(prev);
                var digitBoundary = char.IsDigit(c) != char.IsDigit(prev);
                if (camel || digitBoundary)
                {
                    Flush();
                }
            }

            if (current.Length == 0)
            {
                start = i;
            }

            current.Append(c);
        }

        Flush();
        return [.. words];
    }

    private static string Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? string.Empty
            : string.Join(' ', value.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>The prepared <paramref name="name"/>; a null one (from a buggy source) matches nothing, as it always did.</summary>
    private static PreparedName Prepare(string? name) =>
        name is null ? PreparedName.Empty : s_names.GetValue(name, static n => new PreparedName(n));

    /// <summary>The prepared <paramref name="query"/>, reused while the same query is scored against a whole list.</summary>
    private static PreparedQuery PrepareQuery(string query)
    {
        if (t_lastQuery is { } last && string.Equals(last.Raw, query, StringComparison.Ordinal))
        {
            return last;
        }

        var prepared = new PreparedQuery(Normalize(query), query);
        t_lastQuery = prepared;
        return prepared;
    }

    /// <summary>A query as every tier needs it: normalized, its words, and its letters without spaces.</summary>
    private sealed class PreparedQuery(string text, string? raw = null)
    {
        /// <summary>The query as typed, to recognize it again (<see cref="PrepareQuery"/>).</summary>
        public string? Raw { get; } = raw;

        /// <summary>Lowercase, trimmed, single spaces.</summary>
        public string Text { get; } = text;

        public string[] Tokens { get; } = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        public string Letters { get; } = text.Replace(" ", string.Empty, StringComparison.Ordinal);

        public bool HasSpace { get; } = text.Contains(' ', StringComparison.Ordinal);
    }

    /// <summary>What every tier needs of a name, worked out once per name.</summary>
    private sealed class PreparedName
    {
        public static readonly PreparedName Empty = new(string.Empty);

        public PreparedName(string name)
        {
            Normalized = Normalize(name);
            Lower = name.ToLowerInvariant();
            LeadingSpaces = name.Length - name.TrimStart().Length;
            Words = WordsWithPositions(name);
            Initials = string.Concat(Words.Select(static w => w.Word[0]));
        }

        /// <summary>Lowercase, trimmed, single spaces: what the exact, start and substring tiers compare.</summary>
        public string Normalized { get; }

        /// <summary>The name lowercased, character for character: highlights and loose fuzzy positions index into it.</summary>
        public string Lower { get; }

        /// <summary>Where the name starts after leading white space.</summary>
        public int LeadingSpaces { get; }

        /// <summary>Lowercase words, split on separators, camelCase and digits, with where each starts in the name.</summary>
        public (string Word, int Start)[] Words { get; }

        /// <summary>Each word's first letter: what the acronym tier compares.</summary>
        public string Initials { get; }
    }
}
