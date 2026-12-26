using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.DevStudio.Widgets;

/// <summary>
/// A section's list behind its search field, GL-free: every entry's display name and content key, and the indices of the
/// ones the query lets through (<see cref="Visible"/>), in list order. <see cref="Matches"/> is the one matching rule of
/// every search in the studio, the QUESTS icon grid's (<see cref="QuestIconPicker"/>) included.
/// </summary>
public sealed class SearchList
{
    private readonly (string Name, string Key)[] _all;

    public SearchList(IEnumerable<(string Name, string Key)> entries)
    {
        _all = [.. entries];
        Visible = [.. Enumerable.Range(0, _all.Length)];
    }

    /// <summary>The indices of the entries that match <see cref="Query"/>, in list order.</summary>
    public IReadOnlyList<int> Visible { get; private set; }

    public string Query { get; private set; } = "";

    public void SetQuery(string query)
    {
        Query = query.Trim();
        Visible = [.. Enumerable.Range(0, _all.Length).Where(i => Matches(Query, _all[i].Name, _all[i].Key))];
    }

    /// <summary>Whether an entry matches <paramref name="query"/> by its display name or its content key, ignoring case; an
    /// empty query matches everything.</summary>
    public static bool Matches(string query, string name, string key) =>
        query.Length == 0
        || name.Contains(query, StringComparison.OrdinalIgnoreCase)
        || key.Contains(query, StringComparison.OrdinalIgnoreCase);
}
