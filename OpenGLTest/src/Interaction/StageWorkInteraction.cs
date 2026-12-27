using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Interaction;

/// <summary>
/// The click that works a staged block by hand (<see cref="Content.Blocks.StageWorkProfile"/>): salt rubbed into a
/// fresh cheese, a knife cutting a wedge off a wheel. The cell goes a stage on through the state write's edit path, and
/// past its last stage the block goes through <see cref="BlockEditor.RemoveBlock"/>. A client claims the click and leaves
/// the work to the server. Owned by <see cref="BlockInteractions"/>; main thread only.
/// </summary>
internal sealed class StageWorkInteraction(World world, ChunkManager chunks, Action<Vector3, byte> writeState,
    Action<Inventory, ushort, int, Vector3> give)
{
    /// <summary>Whether a tool in hand works the block in the cell, so a left-click does it too; an item (the salt) is only
    /// ever rubbed in with a right-click.</summary>
    internal bool TakesTool(Item? held, Vector3 cell)
    {
        var (x, y, z) = cell.BlockCell();
        return chunks.TryGetCell(x, y, z, out var id, out var state)
            && BlockType.ById[id]?.StageWork is { ToolTag: not null } work && work.Takes(held, state);
    }

    /// <summary>Works the cell <paramref name="player"/> aims at with what is in hand; false (nothing done) when they do
    /// not go together.</summary>
    internal bool TryUse(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var (x, y, z) = hit.BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out var state) || BlockType.ById[id] is not { StageWork: { } work } type)
            return false;
        var inventory = player.Inventory;
        var held = inventory.HeldItem;
        if (!work.Takes(held, state)) return false;
        if (world.IsClientMode) return true;

        var cell = new Vector3(x, y, z);
        if (work.ItemId != 0 && !player.IsCreative) inventory.ConsumeSelected();
        var sfx = work.Sfx ?? (work.ItemId != 0 ? held!.InsertSfx : type.Sfx);
        if (sfx != null) world.Sounds.PlayAt(sfx, cell + new Vector3(0.5f));
        if (state + 1 < type.StageCount)
        {
            writeState(cell, (byte)(state + 1));
            world.Smithing.Aging.Track((x, y, z), id, (byte)(state + 1));
        }
        else world.Edits.RemoveBlock(hit, player, pickedUp: true);
        if (work.GivesId != 0) give(inventory, work.GivesId, 1, cell);
        return true;
    }
}
