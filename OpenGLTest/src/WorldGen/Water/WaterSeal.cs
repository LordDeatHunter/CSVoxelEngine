using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Keeps every water surface above the sea level flat and walled in, on the heightmap (<see cref="TerrainGenerator.Compute"/>
/// calls <see cref="Shape"/> on each column after the ravine and canyon cuts, before the waterfalls): a raised river's level
/// drops in steps (<see cref="HighRivers"/>), so two channel columns side by side can stand at different levels, and a
/// bank can sit lower than the water beside it. Two rules, each reading only the column itself and its four neighbors'
/// <see cref="WaterBodies.PotentialLevel"/> (a pure function of position, so both sides of a chunk border agree):
/// <list type="bullet">
/// <item>A <b>sill</b>: a column holding water above the sea level beside a neighbor that can hold lower water is the step
/// itself, a dry column of bare stone standing at its own level, so the upper pool ends against it and never spills.</item>
/// <item>A <b>bank</b>: a dry column (a sill included) lower than a neighbor's raised level is lifted to that level.</item>
/// </list>
/// After both, no column with raised water touches a lower wet column or lower dry ground, so the water has nowhere to go
/// (cave openings under and beside it are plugged per cell by <see cref="ElevatedWaterSeal"/>). Both only ever raise ground,
/// so they open no new leak, and both are the identity at and under the sea level, where the lowland rivers, the ponds by
/// the sea and the coast keep their bits.
/// </summary>
internal static class WaterSeal
{
    private static readonly (int X, int Z)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>
    /// Applies the sill and bank rules to the column (x, z), whose own surface-water fields are given: its lake weight and
    /// surface, its river level and channel reach (<see cref="WaterBodies.SampleSurfaceWater(float, float, float, out float, out int, out int, out float, out int, out int, out float, out bool, out float)"/>)
    /// and a great lake's guard. Returns whether the column became a sill (the caller strips its soil to stone).
    /// Columns that can neither hold raised water nor border it are skipped before any neighbor is read.
    /// </summary>
    internal static bool Shape(float x, float z, float lakeWeight, int lakeSurface, int riverLevel, float riverReach,
        float guard, ref int bed, ref int height, ref int waterLevel)
    {
        if (!HighRivers.Active) return false;
        if (!MayBorderRaisedWater(x, z, lakeWeight, lakeSurface, riverLevel, riverReach, guard)) return false;

        Span<int> levels = stackalloc int[4];
        for (var k = 0; k < 4; k++)
            levels[k] = WaterBodies.PotentialLevel(x + Neighbors[k].X, z + Neighbors[k].Z);

        var sill = false;
        var own = waterLevel;
        if (own > WorldGenerationConfig.SeaLevel && own != WaterBodies.NoWater && bed < own)
        {
            foreach (var level in levels)
            {
                if (level == WaterBodies.NoWater || level >= own) continue;
                sill = true;
                break;
            }
            if (!sill) return false;
            Raise(ref bed, ref height, own);
            waterLevel = WaterBodies.NoWater;
        }
        else if (bed < own)
        {
            // Wet at or under the sea level: nothing raised can stand beside it unsealed but a higher neighbor, which
            // seals itself as a sill
            return false;
        }

        foreach (var level in levels)
            if (level > WorldGenerationConfig.SeaLevel && level != WaterBodies.NoWater && height < level)
                Raise(ref bed, ref height, level);
        return sill;
    }

    /// <summary>Whether the column (x, z) can hold raised water or border it: inside a pond's bowl (a pond's weight passes
    /// its threshold only well inside its rim, so a column next to its water has some weight), near a river's channel
    /// (<see cref="HighWaterConfig.RiverNearShare"/>) where it or a neighbor stands raised, or inside a great lake's guard
    /// (its ramp steps).</summary>
    private static bool MayBorderRaisedWater(float x, float z, float lakeWeight, int lakeSurface, int riverLevel,
        float riverReach, float guard)
    {
        if (lakeWeight > 0f && lakeSurface > WorldGenerationConfig.SeaLevel) return true;
        if (riverReach >= HighWaterConfig.RiverNearShare) return false;
        if (guard > 0f) return true;
        if (riverLevel > WorldGenerationConfig.SeaLevel || HighRivers.LevelAt(x, z) > WorldGenerationConfig.SeaLevel)
            return true;
        foreach (var (dx, dz) in Neighbors)
            if (HighRivers.LevelAt(x + dx, z + dz) > WorldGenerationConfig.SeaLevel)
                return true;
        return false;
    }

    private static void Raise(ref int bed, ref int height, int to)
    {
        if (height < to) height = to;
        if (bed < to) bed = to;
    }
}
