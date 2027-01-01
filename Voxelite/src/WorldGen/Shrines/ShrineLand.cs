using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// The land one shrine is planned in, as the plan asks about it: rock that no hall of the underground jungle opens, and the
/// ground over the way with the rivers, lakes and gorges in it. Reads only the land's own pure functions
/// (<see cref="TerrainGenerator.LandHeight"/> and the like, never the finished columns, which ask for the shrine), and
/// remembers what it read for the length of one plan.
/// </summary>
internal sealed class ShrineLand
{
    // A river far under this row does not exist, so a way below it needs no look at the ground
    private const int DeepRow = WorldGenerationConfig.SeaLevel - 40;

    private readonly Dictionary<(int X, int Z), int> _ground = [];

    /// <summary>Whether the rows <paramref name="y0"/>..<paramref name="y1"/> of the column are rock the underground jungle
    /// neither opens nor lays its ground or roof in.</summary>
    internal static bool IsRock(int x, int z, int y0, int y1)
    {
        if (y0 > UnderJungleLand.TopY + UnderJungleStamp.RoofDepth) return true;
        var column = UnderJungleLand.ColumnAt(x, z);
        return !column.IsOpen || y1 < column.Floor - UnderJungleStamp.GroundDepth
            || y0 > Math.Max(column.Roof, column.Spring) + UnderJungleStamp.RoofDepth;
    }

    /// <summary>The highest solid cell over the column that nothing cuts into: the ground, or the bed of the water or the
    /// gorge there.</summary>
    internal int GroundAt(int x, int z)
    {
        if (_ground.TryGetValue((x, z), out var ground)) return ground;
        // The gorges as deep as their noises would cut them: how deep they do cut depends on sites that ask for the shrine
        ground = (int)MathF.Floor(TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _)) - TerrainGenerator.RavineDepthAt(x, z);
        ground -= TerrainCanyons.DepthUnheld(x, z, ground, 0f, 1f);
        var water = WaterBodies.PotentialLevel(x, z);
        if (water != WaterBodies.NoWater) ground = Math.Min(ground, water) - JungleShrineConfig.WaterBedDepth;
        return _ground[(x, z)] = ground;
    }

    /// <summary>Whether a river, lake or pond may stand in the column.</summary>
    internal static bool IsWet(int x, int z) => WaterBodies.PotentialLevel(x, z) != WaterBodies.NoWater;

    /// <summary>Up to <paramref name="count"/> places round the column where a shrine could stand on nearly level, dry ground, no
    /// farther than <see cref="JungleShrineConfig.AimReach"/>, in an order of <paramref name="hash"/>'s own.</summary>
    internal List<(int X, int Z)> LevelPlaces(int x, int z, ulong hash, int count)
    {
        // The places and what they read share one grid, so most of it is read once
        const int step = 8, across = 2 * JungleShrineConfig.AimReach / step + 1;
        var places = new List<(int X, int Z)>(count);
        var start = (int)(SplitMix64.Mix(hash) % (across * across));
        for (var i = 0; i < across * across && places.Count < count; i++)
        {
            // A prime step walks through the whole square once
            var pick = (start + i * 607) % (across * across);
            int px = (x / step + pick / across - across / 2) * step, pz = (z / step + pick % across - across / 2) * step;
            if (IsLevel(px, pz, step)) places.Add((px, pz));
        }
        return places;
    }

    private bool IsLevel(int x, int z, int step)
    {
        if (TerrainGenerator.BiomeAt(x, z) != Biome.Jungle) return false;
        var (low, high) = (int.MaxValue, int.MinValue);
        for (var dx = -2; dx <= 2; dx++)
        for (var dz = -2; dz <= 2; dz++)
        {
            var ground = GroundAt(x + dx * step, z + dz * step);
            (low, high) = (Math.Min(low, ground), Math.Max(high, ground));
            if (high - low > JungleShrineConfig.MaxGroundSpread || low <= ShrineTemple.LowestGround
                || IsWet(x + dx * step, z + dz * step)) return false;
        }
        return true;
    }

    /// <summary>Whether a piece of the way lies wholly in rock, under the ground by <see cref="JungleShrineConfig.Cover"/>
    /// everywhere. The first <paramref name="bare"/> columns from a passage's upper end need no cover (they lie under the
    /// shrine).</summary>
    internal bool Holds(in ShrinePiece piece, int bare = 0)
    {
        if (!piece.IsPassage)
        {
            var reach = piece.Size + 2;
            for (var dx = -reach; dx <= reach; dx++)
            for (var dz = -reach; dz <= reach; dz++)
                if (!IsRock(piece.X + dx, piece.Z + dz, piece.Y - 2, piece.Y + piece.Height + 1)) return false;
            for (var dx = -reach; dx <= reach; dx += 2)
            for (var dz = -reach; dz <= reach; dz += 2)
                if (!IsCovered(piece.X + dx, piece.Z + dz, piece.Y + piece.Height, JungleShrineConfig.Cover)) return false;
            return true;
        }

        var frame = piece.Frame;
        for (var i = 0; i < piece.Size; i++)
        for (var u = -3; u <= 3; u++)
        {
            var (x, _, z) = frame.At(u, 0, i);
            if (!IsRock(x, z, piece.LevelAt(i) - 2, piece.TopAt(i) + 2)) return false;
            if (i >= piece.Size - bare || ((i | u) & 1) != 0) continue;
            // The last few columns before the shrine lie shallow: the ground there is eased to its level
            var cover = i >= piece.Size - bare - 3 ? 0 : JungleShrineConfig.Cover;
            if (!IsCovered(x, z, piece.TopAt(i) + 1, cover)) return false;
        }
        return true;
    }

    private bool IsCovered(int x, int z, int top, int cover) => top < DeepRow || top + cover <= GroundAt(x, z);
}
