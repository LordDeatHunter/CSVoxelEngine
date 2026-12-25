using System;
using System.Numerics;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden;

/// <summary>Where a room's small key floats, a pure function of the site, so the side that hands it out and every side that
/// draws it agree without a word.</summary>
public static class GardenKeys
{
    /// <summary>The middle of the key of <paramref name="space"/>: over the pedestal of a key room, over the pool of a
    /// waterfall room, over the turf in the middle of any other.</summary>
    public static Vector3 SpotOf(GardenSite site, GardenSpace space)
    {
        if (RisesFrom(site, space) is { } pool)
        {
            var (poolX, poolZ) = site.ToWorld(pool.U, pool.V);
            return new Vector3(poolX + 0.5f, pool.Y + GardenPlayConfig.KeyOverPool, poolZ + 0.5f);
        }
        var (x, z) = site.ToWorld(space.Box.CenterU, space.Box.CenterV);
        var rows = space.Purpose == GardenRoomPurpose.Key ? GardenPlayConfig.KeyOverPedestal : GardenPlayConfig.KeyOverFloor;
        return new Vector3(x + 0.5f, space.FloorY + rows, z + 0.5f);
    }

    /// <summary>The cell of water the key of <paramref name="space"/> rises from, or null for one that just appears.</summary>
    internal static GardenCell? RisesFrom(GardenSite site, GardenSpace space) =>
        space.Purpose == GardenRoomPurpose.Puzzle ? site.Furniture.PuzzleOf(space.Index)?.KeyOver : null;

    /// <summary>Whether a player whose eye is at <paramref name="eye"/> is near enough to take a key at
    /// <paramref name="spot"/>.</summary>
    internal static bool InReach(Vector3 spot, Vector3 eye)
    {
        float dx = eye.X - spot.X, dz = eye.Z - spot.Z;
        return dx * dx + dz * dz <= GardenPlayConfig.KeyReachBlocks * GardenPlayConfig.KeyReachBlocks
               && MathF.Abs(eye.Y - spot.Y) <= GardenPlayConfig.KeyReachRows;
    }
}
