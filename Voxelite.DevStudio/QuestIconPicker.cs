using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.DevStudio.Widgets;
using VoxelEngine.Entities;

namespace VoxelEngine.DevStudio;

/// <summary>
/// The QUESTS tab's icon grid, GL-free: every item, block and entity a quest may name, and the ones the search and the
/// kind filters let through (<see cref="Visible"/>). A query matches an entry's display name or its quest name
/// (<see cref="IconEntry.Key"/>) by the rule of every search in the studio (<see cref="SearchList.Matches"/>).
/// </summary>
public sealed class QuestIconPicker
{
    private readonly bool[] _shown = [true, true, true];

    public QuestIconPicker(IEnumerable<IconEntry> all)
    {
        All = [.. all];
        Visible = All;
    }

    /// <summary>The grid's entries for the content loaded: the studio's items and blocks in its grid order, then every
    /// registered entity by display name.</summary>
    public static QuestIconPicker FromContent(IEnumerable<GridEntry> itemsAndBlocks) =>
        new(itemsAndBlocks
            .Select(e => new IconEntry(e.IsBlock ? IconKind.Block : IconKind.Item, e.Id, e.Name, QuestEditorState.ContentName(e.Id)))
            .Concat(EntityRegistry.ByName.Values
                .OrderBy(t => t.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Select(t => new IconEntry(IconKind.Entity, 0, t.DisplayName, t.Name))));

    public IReadOnlyList<IconEntry> All { get; }

    /// <summary>The entries the query and the filters let through, in grid order.</summary>
    public IReadOnlyList<IconEntry> Visible { get; private set; }

    public string Query { get; private set; } = "";

    public bool Shows(IconKind kind) => _shown[(int)kind];

    public void Toggle(IconKind kind)
    {
        _shown[(int)kind] = !_shown[(int)kind];
        Refresh();
    }

    public void SetQuery(string query)
    {
        Query = query.Trim();
        Refresh();
    }

    /// <summary>The entry a requirement of <paramref name="type"/> names as <paramref name="target"/>, or null for a tag, an
    /// unknown name or a type that names nothing.</summary>
    public IconEntry? Named(string? type, string target)
    {
        foreach (var entry in All)
            if (entry.Key == target && QuestRequirementFields.Accepts(type, entry.Kind))
                return entry;
        return null;
    }

    private void Refresh() => Visible = [.. All.Where(e => Shows(e.Kind) && SearchList.Matches(Query, e.Name, e.Key))];
}
