using System;

namespace VoxelEngine.Content.Recipes;

/// <summary>One compiled crafting recipe: what it makes and what one craft consumes.</summary>
public sealed class CraftingRecipe
{
    public CraftingRecipe(string name, ushort resultId, int resultCount, Ingredient[] ingredients,
        string? toolTag = null, ushort[]? toolIds = null, ushort stationId = 0)
    {
        StationId = stationId;
        Name = name;
        ResultId = resultId;
        ResultCount = resultCount;
        Ingredients = ingredients;
        ToolTag = toolTag;
        ToolIds = toolIds ?? [];
    }

    /// <summary>Recipe file name, for error messages.</summary>
    public string Name { get; }

    /// <summary>What one craft adds.</summary>
    public ushort ResultId { get; }

    /// <summary>How many of the result one craft adds.</summary>
    public int ResultCount { get; }

    /// <summary>What one craft consumes.</summary>
    public Ingredient[] Ingredients { get; }

    /// <summary>Tag of the tool the craft is worked with (a saw), or null when it needs none. The tool is not
    /// consumed: each craft spends one of its durability (the inventory's crafting rules).</summary>
    public string? ToolTag { get; }

    /// <summary>Every tool id that works the craft: <see cref="ToolTag"/>'s members, empty without one.</summary>
    public ushort[] ToolIds { get; }

    /// <summary>Whether the craft needs a tool from <see cref="ToolTag"/>.</summary>
    public bool NeedsTool => ToolTag != null;

    /// <summary>The block the crafter must stand near (a workbench), or 0 for a craft made anywhere by hand.</summary>
    public ushort StationId { get; }

    /// <summary>Whether the craft needs a station near the crafter (<see cref="StationId"/>).</summary>
    public bool NeedsStation => StationId != 0;

    /// <summary>
    /// One consumed ingredient: either a single id (<see cref="IsTag"/> false) or a named tag
    /// whose <see cref="MemberIds"/> the player picks from at craft time (e.g. "any log").
    /// Tags resolve through <see cref="ContentRegistry"/> like loot entries do — no per-id
    /// branches at the call sites.
    /// </summary>
    public readonly record struct Ingredient(ushort Id, int Count, string? Tag = null, ushort[]? MemberIds = null)
    {
        /// <summary>Whether this ingredient accepts any member of <see cref="Tag"/>.</summary>
        public bool IsTag => Tag != null;

        /// <summary>Every id this ingredient accepts: the tag members, or just <see cref="Id"/>.</summary>
        public ushort[] AcceptedIds => MemberIds ?? [Id];

        /// <summary>Whether this id satisfies the ingredient (single id or tag member).</summary>
        public bool Accepts(ushort id) => !IsTag ? id == Id : MemberIds != null && Array.IndexOf(MemberIds, id) >= 0;
    }
}
