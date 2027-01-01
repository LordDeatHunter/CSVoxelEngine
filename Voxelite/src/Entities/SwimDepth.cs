using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities;

/// <summary>
/// The GL-free, state-free depth rules of a swimmer (<see cref="Mob.Swims"/>): how deep the water of a column is,
/// how deep a body needs it, whether a body is in water at all, and where the nearest water deep enough (or any
/// water, for a beached body) lies. Water shallower than a body needs is a wall to its steering
/// (<see cref="FlightSteering.AvoidDry"/>), so a fish never strands itself on a shelf a block deep. Main thread (it
/// reads the live chunk map).
/// </summary>
public static class SwimDepth
{
    // Water this deep under a cell already counts as deep for any body: the walk down stops there
    private const int MaxScanCells = 32;

    /// <summary>The depth a body <paramref name="bodyHeight"/> tall needs to swim in: its height plus
    /// <see cref="WildlifeConfig.SwimDepthMarginBlocks"/> (room under it and the surface margin over it).</summary>
    public static float Needed(float bodyHeight) => bodyHeight + WildlifeConfig.SwimDepthMarginBlocks;

    /// <summary>
    /// How deep the water is in the column of cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>):
    /// from the top of the bed under it (the first cell down that holds no fluid) to the column's surface, 0 when
    /// that cell holds no fluid. A column deeper than the walk reads as at least that deep.
    /// </summary>
    public static float WaterDepth(ChunkManager chunks, int x, int y, int z)
    {
        var top = chunks.GetFluidColumnTopGlobal(x, y, z);
        if (float.IsNegativeInfinity(top)) return 0f;
        var bed = y;
        while (bed > y - MaxScanCells && BlockType.HoldsFluid(chunks.GetBlockGlobal(x, bed - 1, z))) bed--;
        return top - bed;
    }

    /// <summary>Whether a body centered at <paramref name="center"/>, <paramref name="halfHeight"/> half tall, is in
    /// water: its center's cell or its belly's holds fluid, so one bobbing at the surface with its back in the air
    /// still swims.</summary>
    public static bool InWater(ChunkManager chunks, Vector3 center, float halfHeight)
    {
        var (x, y, z) = center.BlockCell();
        if (BlockType.HoldsFluid(chunks.GetBlockGlobal(x, y, z))) return true;
        var belly = MathUtils.FloorToInt(center.Y - halfHeight * 0.5f);
        return belly != y && BlockType.HoldsFluid(chunks.GetBlockGlobal(x, belly, z));
    }

    /// <summary>
    /// The center of the nearest column at least <paramref name="needed"/> deep around <paramref name="center"/>,
    /// searched ring by ring out to <paramref name="radius"/> blocks in the water layer of the center's cell; null when
    /// there is none.
    /// </summary>
    public static Vector3? NearestDeep(ChunkManager chunks, Vector3 center, float needed, int radius)
    {
        var (_, y, _) = center.BlockCell();
        return NearestRing(center, radius, (cx, cz) => WaterDepth(chunks, cx, y, cz) >= needed ? y : null);
    }

    /// <summary>
    /// The center of the nearest water cell around a beached body at <paramref name="center"/>: in its own layer or
    /// up to two below (water down a bank), searched ring by ring out to <paramref name="radius"/> blocks; null when
    /// there is none.
    /// </summary>
    public static Vector3? NearestWater(ChunkManager chunks, Vector3 center, int radius)
    {
        var (_, y, _) = center.BlockCell();
        return NearestRing(center, radius, (cx, cz) =>
        {
            for (var cy = y; cy >= y - 2; cy--)
                if (BlockType.HoldsFluid(chunks.GetBlockGlobal(cx, cy, cz))) return cy;
            return null;
        });
    }

    // The nearest cell of the first ring (Chebyshev 1..radius) where layerOf answers a layer, as that cell's center
    private static Vector3? NearestRing(Vector3 center, int radius, Func<int, int, int?> layerOf)
    {
        var (x, _, z) = center.BlockCell();
        for (var r = 1; r <= radius; r++)
        {
            Vector3? best = null;
            var bestSquared = float.MaxValue;
            for (var dx = -r; dx <= r; dx++)
            for (var dz = -r; dz <= r; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                if (layerOf(x + dx, z + dz) is not { } layer) continue;
                var cell = new Vector3(x + dx + 0.5f, layer + 0.5f, z + dz + 0.5f);
                var squared = new Vector2(cell.X - center.X, cell.Z - center.Z).LengthSquared();
                if (squared >= bestSquared) continue;
                bestSquared = squared;
                best = cell;
            }
            if (best != null) return best;
        }
        return null;
    }
}
