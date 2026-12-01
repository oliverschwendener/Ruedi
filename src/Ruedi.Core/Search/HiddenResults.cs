namespace Ruedi.Core.Search;

/// <summary>A result the user hid, as the "Hidden results" settings page lists it.</summary>
/// <param name="Id">The hidden <see cref="SearchResult.Id"/>, e.g. "apps:&lt;AUMID&gt;".</param>
/// <param name="ProviderId">The source it came from (the part of the ID before the first colon).</param>
/// <param name="Title">
/// Its title as the source names it now, or, when the source no longer has it (an uninstalled app, a deleted bookmark,
/// a source that is off), the source's own ID for it (the part after the colon).
/// </param>
/// <param name="IsFound">Whether the source still has it: <see cref="Title"/> is its real title.</param>
public sealed record HiddenResult(string Id, string ProviderId, string Title, bool IsFound);

/// <summary>
/// Hidden results are stored by ID only (<c>settings.json</c> → <c>hidden</c>). Their titles are looked up when
/// they're listed, in each source's list without a search term, which has every item a list source knows.
/// </summary>
public static class HiddenResults
{
    /// <summary>"apps:Microsoft.WindowsCalculator…!App" → ("apps", "Microsoft.WindowsCalculator…!App").</summary>
    public static (string ProviderId, string LocalId) Split(string id)
    {
        var colon = id.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? (string.Empty, id) : (id[..colon], id[(colon + 1)..]);
    }

    /// <summary>The sources whose lists are needed to name <paramref name="hiddenIds"/>.</summary>
    public static IReadOnlySet<string> ProviderIds(IEnumerable<string> hiddenIds) =>
        hiddenIds.Select(static id => Split(id).ProviderId).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Names each hidden ID from <paramref name="listOf"/> (a source's full list by provider ID; null when the source
    /// couldn't be asked), alphabetical by title.
    /// </summary>
    public static List<HiddenResult> Resolve(
        IEnumerable<string> hiddenIds, Func<string, IReadOnlyList<SearchResult>?> listOf)
    {
        var lists = new Dictionary<string, Dictionary<string, SearchResult>>(StringComparer.Ordinal);
        var resolved = new List<HiddenResult>();
        foreach (var id in hiddenIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var (providerId, localId) = Split(id);
            if (!lists.TryGetValue(providerId, out var byId))
            {
                byId = new Dictionary<string, SearchResult>(StringComparer.OrdinalIgnoreCase);
                foreach (var result in listOf(providerId) ?? [])
                {
                    byId.TryAdd(result.Id, result);
                }

                lists[providerId] = byId;
            }

            resolved.Add(byId.TryGetValue(id, out var found)
                ? new HiddenResult(id, providerId, found.Title, IsFound: true)
                : new HiddenResult(id, providerId, localId, IsFound: false));
        }

        resolved.Sort(static (a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Title, b.Title));
        return resolved;
    }
}
