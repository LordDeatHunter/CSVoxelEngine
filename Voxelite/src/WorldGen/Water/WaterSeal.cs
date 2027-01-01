using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Keeps every raised water surface walled in at its sides, on the heightmap (<see cref="TerrainGenerator.Compute"/> calls
/// <see cref="Shape"/> on each column after the ravine and canyon cuts, before the waterfalls): a raised river's level drops
/// in steps (<see cref="HighRivers"/>), so a bank can sit lower than the water beside it. The <b>bank</b> rule: a dry
/// column lower than a neighbor's raised <see cref="WaterBodies.PotentialLevel"/> (a pure function of position, so both
/// sides of a chunk border agree) is lifted to that level. A wet column is left as it is: where it stands beside lower
/// water the step pours over as a cascade (<see cref="ElevatedWaterSeal"/> writes the falling sheet into the lower
/// column), so no weir stands across the channel. After the rule, raised water touches only other water, and dry ground
/// at least as high (cave openings under and beside it are plugged per cell by <see cref="ElevatedWaterSeal"/>). It only
/// ever raises ground, so it opens no new leak, and it is the identity at and under the sea level, where the lowland
/// rivers, the ponds by the sea and the coast keep their bits.
/// </summary>
internal static class WaterSeal
{
    private static readonly (int X, int Z)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    // The levels a thread asked for last, one slot to each place of a square that repeats over the world and holds a chunk
    // column with its border: every column is the neighbor of four
    private struct LevelSlot
    {
        internal int Epoch, Level;
        internal float X, Z;
    }

    private const int SlotSide = 32;
    [ThreadStatic] private static LevelSlot[]? t_levels;
    private static int _epoch = 1;

    /// <summary>Drops every remembered level. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => _epoch++;

    /// <summary>
    /// Applies the bank rule to the column (x, z), whose own surface-water fields are given: its lake weight and surface,
    /// its river level and channel reach (<see cref="WaterBodies.SampleSurfaceWater(float, float, float, out float, out int, out int, out float, out int, out int, out float, out bool, out float)"/>)
    /// and a great lake's guard. Wet columns, and columns that can neither hold raised water nor border it, are skipped
    /// before any neighbor is read.
    /// </summary>
    internal static void Shape(float x, float z, float lakeWeight, int lakeSurface, int riverLevel, float riverReach,
        float guard, ref int bed, ref int height, int waterLevel)
    {
        if (!HighRivers.Active) return;
        if (bed < waterLevel) return;
        if (!MayBorderRaisedWater(x, z, lakeWeight, lakeSurface, riverLevel, riverReach, guard)) return;

        for (var k = 0; k < 4; k++)
        {
            var level = LevelAt(x + Neighbors[k].X, z + Neighbors[k].Z);
            if (level > WorldGenerationConfig.SeaLevel && level != WaterBodies.NoWater && height < level)
                Raise(ref bed, ref height, level);
        }
    }

    private static int LevelAt(float x, float z)
    {
        ref var slot = ref (t_levels ??= new LevelSlot[SlotSide * SlotSide])[
            ((int)x & (SlotSide - 1)) * SlotSide + ((int)z & (SlotSide - 1))];
        if (slot.Epoch == _epoch && slot.X == x && slot.Z == z) return slot.Level;
        var level = WaterBodies.PotentialLevel(x, z);
        slot = new LevelSlot { Epoch = _epoch, Level = level, X = x, Z = z };
        return level;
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
