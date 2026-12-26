using System.Linq;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Discovery;

/// <summary>
/// What the Codex Arcana scans enters the scanner's Field Guide: a creature as if they had hit it, a block or item as if
/// they had obtained it. A block the guide has no page for (a wall torch, a kiln's part, a kelp stalk) opens the page of
/// what it stands for (<see cref="PageOf"/>). A moment has no page. The authoritative side decides, a client predicts the
/// same on its mirror.
/// </summary>
internal static class ScanDiscovery
{
    /// <summary>Notes the thing with study key <paramref name="thing"/> (<see cref="ArcanaThings"/>) as discovered; whether
    /// anything about it was new to the player.</summary>
    internal static bool Note(Inventory inventory, string thing)
    {
        if (thing.StartsWith(ArcanaThings.MobPrefix, System.StringComparison.Ordinal))
            return EntityRegistry.TryGet(thing[ArcanaThings.MobPrefix.Length..]) is { } type
                   && CreatureDiscovery.Note(inventory, type);
        if (!SaveNames.TryResolve(thing, out var id)) return false;
        var isNew = inventory.MarkKnown(id);
        return inventory.MarkKnown(PageOf(id)) || isNew;
    }

    /// <summary>Notes everything already studied: a save from before scans opened pages has them open once loaded.</summary>
    internal static void NoteStudied(Inventory inventory)
    {
        foreach (var thing in inventory.Arcana.Scanned) Note(inventory, thing);
    }

    /// <summary>
    /// The id whose page the guide lists for <paramref name="id"/>: a multiblock's anchor for any part of it, the block a
    /// variant is picked as, the item that is set down as the block, else the one thing breaking it can give (a crop's
    /// seeds, a stump's log). A block with a page of its own, or with none to be found, answers itself.
    /// </summary>
    internal static ushort PageOf(ushort id)
    {
        if (BlockType.ById[id] is not { } block) return id;
        if (block.MultiblockAnchorId != 0) return block.MultiblockAnchorId;
        if (block.HasItem || MultiblockPattern.Of(block) != null) return id;
        if (block.ItemBlockId != 0) return block.ItemBlockId;
        foreach (var item in ItemRegistry.All)
            if (IsSetDownAs(item, block)) return item.Id;
        return block.LootTable?.PossibleItems() is { Count: 1 } gives ? gives.First() : id;
    }

    // A vessel stood on the ground, an ingot in a pile, a pebble or branch in a pile of its own kind
    private static bool IsSetDownAs(Item item, BlockType block) =>
        item.StandsAsId == block.Id || item.IngotBlockId == block.Id
        || (item.UseAction == ItemUseAction.PlaceStack && item.UseBlockId == block.Id && item.Id != block.PileSecondaryItemId);
}
