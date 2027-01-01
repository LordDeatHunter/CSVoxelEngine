using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.DevStudio.Machines;
using VoxelEngine.DevStudio.Widgets;
using VoxelEngine.Items;
using VoxelEngine.Player;

namespace VoxelEngine.DevStudio;

/// <summary>
/// What DevStudio's sections show, GL-free: which section is open, each one's model and its timeline, and the searched list
/// its left panel picks from. Every list keeps its own query and selection while another is shown. The QUESTS section's
/// list is <see cref="QuestIcons"/>, which the quest page picks from itself. It snapshots the registries, so build it only
/// after the content is loaded.
/// </summary>
public sealed class StudioSections
{
    private readonly SearchList _items;
    private readonly SearchList _entities;
    private readonly SearchList _trees;
    private readonly SearchList _machines;
    private readonly SearchList _multiblocks;
    private readonly SearchList _statues;

    /// <param name="player">The model the ITEMS section poses.</param>
    public StudioSections(PlayerModel player)
    {
        Items = GridEntry.FromContent();
        QuestIcons = QuestIconPicker.FromContent(Items);
        Player = new PlayerPreviewState(player);
        // The quest grid opens with the same items and blocks in the same order, so its names and keys are theirs too
        _items = new SearchList(QuestIcons.All.Take(Items.Count).Select(e => (e.Name, e.Key)));
        _entities = new SearchList(Entities.Entries.Select(e => (e.DisplayName, e.Name)));
        _trees = new SearchList(Trees.Entries.Select(t => (TreePreviewState.DisplayNameOf(t), t.Name)));
        _machines = Blocks(MachineGroup.Machines);
        _multiblocks = Blocks(MachineGroup.Multiblocks);
        _statues = new SearchList(Statues.Entries.Select(s => (s.ToString(), s.ToString())));

        PlayerClock.Attach(Player);
        EntityClock.Attach(Entities);
        if (Items.Count > 0) Editor.Select(Items[0].Id);
    }

    private SearchList Blocks(MachineGroup group) =>
        new(Machines.Of(group).Entries.Select(b => (b.DisplayName, b.Name)));

    /// <summary>The open section.</summary>
    public StudioTab Tab { get; set; }

    /// <summary>What the ITEMS section's last action came to, shown over its controls.</summary>
    public string Status { get; set; } = "";

    public IReadOnlyList<GridEntry> Items { get; }

    public ItemDisplayEditor Editor { get; } = new();

    public PlayerPreviewState Player { get; }

    public EntityPreviewState Entities { get; } = new();

    public TreePreviewState Trees { get; } = new();

    public MachineSection Machines { get; } = new();

    public StatuePreviewState Statues { get; } = new();

    public QuestIconPicker QuestIcons { get; }

    public AnimationClock PlayerClock { get; } = new();

    public AnimationClock EntityClock { get; } = new();

    /// <summary>The open section's timeline, or null for one nothing animates in: a tree changes on a step, a seed or a
    /// species, a statue on its sliders and a quest graph on an edit.</summary>
    public AnimationClock? Clock => Tab switch
    {
        StudioTab.Items => PlayerClock,
        StudioTab.Entities => EntityClock,
        StudioTab.Machines => Machines.Clock,
        _ => null,
    };

    /// <summary>Every timeline, for a setting they share.</summary>
    public IEnumerable<AnimationClock> Clocks => [PlayerClock, EntityClock, Machines.Clock];

    // The open section's list; the QUESTS section has the icon grid instead
    private SearchList? List => Tab switch
    {
        StudioTab.Items => _items,
        StudioTab.Entities => _entities,
        StudioTab.Trees => _trees,
        StudioTab.Machines => Machines.Group == MachineGroup.Multiblocks ? _multiblocks : _machines,
        StudioTab.Statues => _statues,
        _ => null,
    };

    /// <summary>What the open list is searched for.</summary>
    public string Query => List?.Query ?? QuestIcons.Query;

    /// <summary>The entries the search lets through, in order: indices into the open section's entries, or null for the
    /// QUESTS section, whose grid holds only the visible ones (<see cref="QuestIconPicker.Visible"/>).</summary>
    public IReadOnlyList<int>? Visible => List?.Visible;

    public int VisibleCount => List?.Visible.Count ?? QuestIcons.Visible.Count;

    public void SetQuery(string query)
    {
        if (List is { } list) list.SetQuery(query);
        else QuestIcons.SetQuery(query);
    }

    /// <summary>The selected entry of the open section, or -1.</summary>
    public int SelectedEntry
    {
        get
        {
            switch (Tab)
            {
                case StudioTab.Items:
                    for (var i = 0; i < Items.Count; i++)
                        if (Items[i].Id == Editor.SelectedId)
                            return i;
                    return -1;
                case StudioTab.Entities: return Entities.SelectedIndex;
                case StudioTab.Trees: return Trees.SelectedIndex;
                case StudioTab.Machines: return Machines.Shown.SelectedIndex;
                case StudioTab.Statues: return Statues.SelectedIndex;
                default: return -1;
            }
        }
    }

    /// <summary>Selects an entry of the open section, its timeline from the start. The QUESTS section picks through its
    /// own page.</summary>
    public void Select(int entry)
    {
        switch (Tab)
        {
            case StudioTab.Items:
                Editor.Select(Items[entry].Id);
                Status = "";
                break;
            case StudioTab.Entities:
                Entities.Select(entry);
                EntityClock.Reset();
                break;
            case StudioTab.Trees:
                Trees.Select(entry);
                break;
            case StudioTab.Machines:
                Machines.Select(entry);
                break;
            case StudioTab.Statues:
                Statues.Select(entry);
                break;
        }
    }

    /// <summary>Opens the section that has <paramref name="name"/> with it selected. A prefix names the section
    /// (<c>machine/</c>, <c>multiblock/</c>, <c>statue/</c>, <c>entity/</c>, <c>tree/</c>), since a bare name such as
    /// "cactus" is a block as well as a species; without one an item goes before an entity before a species. False, with
    /// the open section unchanged, when nothing is called that.</summary>
    public bool SelectByName(string name)
    {
        if (MachineSection.Owns(name)) return Open(StudioTab.Machines, Machines.SelectByName(name));
        if (Prefixed(name, StatuePreviewState.NamePrefix)) return Open(StudioTab.Statues, Statues.SelectByName(name));
        if (Prefixed(name, EntityPreviewState.NamePrefix))
            return Open(StudioTab.Entities, Entities.SelectByName(name[EntityPreviewState.NamePrefix.Length..]));
        if (Prefixed(name, TreePreviewState.NamePrefix)) return Open(StudioTab.Trees, Trees.SelectByName(name));
        return Open(StudioTab.Items, SelectItem(name))
               || Open(StudioTab.Entities, Entities.SelectByName(name))
               || Open(StudioTab.Trees, Trees.SelectByName(name));
    }

    private static bool Prefixed(string name, string prefix) => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    private bool Open(StudioTab tab, bool found)
    {
        if (found) Tab = tab;
        return found;
    }

    // An item or block by its display name or its JSON's file name
    private bool SelectItem(string name)
    {
        foreach (var entry in Items)
        {
            if (!entry.Name.Equals(name, StringComparison.OrdinalIgnoreCase)
                && ItemRegistry.TryGet(entry.Id)?.SourceName.Equals(name, StringComparison.OrdinalIgnoreCase) != true)
                continue;
            Editor.Select(entry.Id);
            return true;
        }
        return false;
    }
}
