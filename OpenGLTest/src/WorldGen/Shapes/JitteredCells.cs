using System;

namespace VoxelEngine.WorldGen.Shapes;

/// <summary>
/// A jittered-grid Voronoi partition of the plane: one hashed point per <c>cellBlocks</c> square cell, moved off the
/// cell's center by up to half its size times <c>jitter</c>. <see cref="Nearest"/> answers the cell whose point is
/// nearest a position and the second nearest, with their distances, so a caller can paint regions (the nearest cell's
/// hash picks its kind), break the ground into blocks (each cell its own lift and tilt) and find the cracks between
/// them (<c>Second - First</c> is small near the line two cells share). Shared shape code for any district or shard
/// pattern; a pure function of the position, the salt and the seed.
/// </summary>
internal static class JitteredCells
{
    /// <summary>The nearest and second-nearest cell points of (<paramref name="x"/>, <paramref name="z"/>).</summary>
    internal static Neighbors Nearest(float x, float z, int cellBlocks, int salt, float jitter)
    {
        var gx = (int)MathF.Floor(x / cellBlocks);
        var gz = (int)MathF.Floor(z / cellBlocks);
        var best = new Cell(0UL, 0f, 0f, float.MaxValue);
        var second = best;
        var seed = WorldGenerationConfig.Seed ^ salt;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            var hash = SplitMix64.Hash(gx + dx, gz + dz, seed);
            var px = (gx + dx + 0.5f + (SplitMix64.Unit(hash, 0) - 0.5f) * jitter) * cellBlocks;
            var pz = (gz + dz + 0.5f + (SplitMix64.Unit(hash, 1) - 0.5f) * jitter) * cellBlocks;
            var ox = x - px;
            var oz = z - pz;
            var d = MathF.Sqrt(ox * ox + oz * oz);
            if (d < best.Distance)
            {
                second = best;
                best = new Cell(hash, px, pz, d);
            }
            else if (d < second.Distance)
            {
                second = new Cell(hash, px, pz, d);
            }
        }
        return new Neighbors(best, second);
    }

    /// <summary>One cell: its hash (index 0 and 1 place its point; 2 on are free for the caller), its point and the
    /// asked position's distance to it.</summary>
    internal readonly record struct Cell(ulong Hash, float X, float Z, float Distance);

    /// <summary>The nearest cell and the second nearest.</summary>
    internal readonly record struct Neighbors(Cell First, Cell Second)
    {
        /// <summary>How far the position stands inside its cell: 0 on the line it shares with the next cell.</summary>
        internal float EdgeGap => Second.Distance - First.Distance;
    }
}
