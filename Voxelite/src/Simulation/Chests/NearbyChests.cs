using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Chests;

/// <summary>
/// The [E] panel's STACK TO NEARBY CHESTS: a <see cref="ChestTransfer.QuickStack"/> into every chest around the player,
/// the nearest first, the same in singleplayer and on the server. Only a chest somebody has used takes part: an unopened
/// one (a ruin's loot, a locked chest) holds no state yet and stays as it is. Main thread only.
/// </summary>
public static class NearbyChests
{
    /// <summary>Stacks <paramref name="inventory"/> into the chests around <paramref name="eye"/> and tells its owner what
    /// came of it. Returns how many units moved.</summary>
    internal static int Stack(World world, Vector3 eye, Inventory inventory)
    {
        var (moved, used) = Stack(world.Stations.Chests, world.GetChunkManager(), eye, inventory);
        world.Accounts.ToastFor(inventory, moved == 0
            ? "Nothing to stack into a nearby chest"
            : $"Stacked {moved} {(moved == 1 ? "item" : "items")} into {used} {(used == 1 ? "chest" : "chests")}");
        return moved;
    }

    /// <summary>Moves what each used chest within <see cref="ChestConfig.NearbyBlocks"/> of <paramref name="eye"/> already
    /// holds a stack of out of the inventory. Returns how many units moved and how many chests took any.</summary>
    public static (int Moved, int Chests) Stack(ChestManager chests, ChunkManager chunks, Vector3 eye, Inventory inventory)
    {
        var near = new List<(float Distance, ChestState Chest)>();
        foreach (var ((x, y, z), chest) in chests.Used)
        {
            var distance = Vector3.DistanceSquared(eye, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f));
            if (distance > ChestConfig.NearbyBlocks * ChestConfig.NearbyBlocks) continue;
            if (ChestManager.TryProfileAt(chunks, x, y, z, out _)) near.Add((distance, chest));
        }
        near.Sort((a, b) => a.Distance.CompareTo(b.Distance));

        var (moved, used) = (0, 0);
        foreach (var (_, chest) in near)
        {
            var units = ChestTransfer.QuickStack(inventory, chest);
            if (units == 0) continue;
            moved += units;
            used++;
        }
        return (moved, used);
    }
}
