using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Entities;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Doors;

/// <summary>
/// Whether a player or a mob still stands in the panel of a door that has arrived: one <see cref="DoorPush"/> found no free
/// side for. The door stays passable (<see cref="ChunkManager.OccupiedDoors"/>) until they have walked out of it
/// (<see cref="DoorSwings.Release"/>), so it never traps anyone.
/// An item drop does not hold a door open: it would stay a hole for as long as the item lies there.
/// </summary>
internal static class DoorOccupancy
{
    /// <summary>Whether any body overlaps the panel of the door whose lower half is the cell (x, y, z).</summary>
    internal static bool IsOccupied(int x, int y, int z, ChunkManager chunks, IReadOnlyList<IMobTarget> players,
        IReadOnlyList<Mob> mobs)
    {
        foreach (var player in players)
            if (Overlaps(x, y, z, BodyCollision.BodyMin(player.Eye), BodyCollision.BodyMax(player.Eye), chunks))
                return true;

        foreach (var mob in mobs)
        {
            if (mob.IsDying) continue;
            var half = new Vector3(mob.BodyHalfExtent, mob.BodyHalfHeight, mob.BodyHalfExtent);
            if (Overlaps(x, y, z, mob.Position - half, mob.Position + half, chunks))
                return true;
        }
        return false;
    }

    private static bool Overlaps(int x, int y, int z, Vector3 min, Vector3 max, ChunkManager chunks)
    {
        for (var half = y; half <= y + 1; half++)
            if (chunks.TryGetCell(x, half, z, out var id, out _) && BlockType.OpenableById[id]
                && TreeWoodShape.OverlapsShape(id, chunks, x, half, z, min, max))
                return true;
        return false;
    }
}
