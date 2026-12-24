using System;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Content.Recipes;

/// <summary>One compiled crafting recipe: what it makes and what one craft consumes.</summary>
public sealed class CraftingRecipe
{
    public CraftingRecipe(string name, ushort resultId, int resultCount, Ingredient[] ingredients,
        ushort stationId = 0, int upgradeIndex = -1)
    {
        StationId = stationId;
        UpgradeIndex = upgradeIndex;
        Name = name;
        ResultId = resultId;
        ResultCount = resultCount;
        Ingredients = ingredients;
    }

    /// <summary>Recipe file name, for error messages.</summary>
    public string Name { get; }

    /// <summary>What one craft adds.</summary>
    public ushort ResultId { get; }

    /// <summary>How many of the result one craft adds.</summary>
    public int ResultCount { get; }

    /// <summary>What one craft consumes.</summary>
    public Ingredient[] Ingredients { get; }

    /// <summary>The block the crafter must stand near (a workbench), or 0 for a craft made anywhere by hand.</summary>
    public ushort StationId { get; }

    /// <summary>Whether the craft needs a station near the crafter (<see cref="StationId"/>).</summary>
    public bool NeedsStation => StationId != 0;

    /// <summary>The row of the station's <see cref="BlockType.Upgrades"/> the station must carry (a saw on the
    /// workbench), or -1 when a plain station does.</summary>
    public int UpgradeIndex { get; }

    /// <summary>The upgrade the station must carry, or null.</summary>
    public StationUpgrade? Upgrade => UpgradeIndex >= 0 ? BlockType.ById[StationId]!.Upgrades[UpgradeIndex] : null;

    /// <summary>Whether the craft needs its station to carry an upgrade (<see cref="Upgrade"/>).</summary>
    public bool NeedsUpgrade => UpgradeIndex >= 0;

    /// <summary>What the crafter's near-station set must hold for this craft (<see cref="StationUpgrade.Key"/>).</summary>
    public int StationKey => StationUpgrade.Key(StationId, UpgradeIndex);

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

        /// <summary>Whether there is anything to pick: more than one id fits. One that has none is fed by itself
        /// (<see cref="UI.InventoryPanel.CraftingSession.AutoFeed"/>).</summary>
        public bool HasAlternatives => MemberIds is { Length: > 1 };

        /// <summary>Whether this id satisfies the ingredient (single id or tag member).</summary>
        public bool Accepts(ushort id) => !IsTag ? id == Id : MemberIds != null && Array.IndexOf(MemberIds, id) >= 0;
    }
}
