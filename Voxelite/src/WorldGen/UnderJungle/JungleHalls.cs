using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// Where the underground jungle's halls lie: one to a <see cref="UnderJungleConfig.CellSize"/> cell whose land is
/// jungle, shrunk until its rim is under jungle too, so the land follows the surface jungle's outline and ends in rock.
/// Every two halls in neighboring cells are joined by a way, which is what makes the halls under one jungle one land.
/// Pure functions of position and seed.
/// </summary>
internal static class JungleHalls
{
    private const int HallSalt = 0x6B01;
    private const int WaySalt = 0x6B02;
    private const int RimSamples = 8;

    private static readonly GenerationalCache<(int X, int Z), JungleHall?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), JungleHall?> BuildFor = static key => Build(key.X, key.Z);

    internal static void ResetCache() => Cache.Clear();

    /// <summary>The hall of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>), or null where the land has none.</summary>
    internal static JungleHall? At(int cellX, int cellZ) => Cache.GetOrAdd((cellX, cellZ), BuildFor);

    internal static int CellOf(int world) => MathUtils.FloorToInt(world / (float)UnderJungleConfig.CellSize);

    /// <summary>Every hall and way that can open a column of the square of side <paramref name="size"/> at (<paramref name="x0"/>,
    /// <paramref name="z0"/>) into the two lists; false when there is none. A hall, its pockets and its warp reach no
    /// further than the cells round its own.</summary>
    internal static bool Collect(int x0, int z0, int size, List<JungleHall> halls, List<JungleWay> ways)
    {
        halls.Clear();
        ways.Clear();
        int cellX0 = CellOf(x0) - 1, cellX1 = CellOf(x0 + size - 1) + 1;
        int cellZ0 = CellOf(z0) - 1, cellZ1 = CellOf(z0 + size - 1) + 1;
        for (var cx = cellX0; cx <= cellX1; cx++)
        for (var cz = cellZ0; cz <= cellZ1; cz++)
        {
            if (At(cx, cz) is not { } hall) continue;
            halls.Add(hall);
            if (cx < cellX1 && At(cx + 1, cz) is { } east) ways.Add(Way(hall, east, cx, cz, 0));
            if (cz < cellZ1 && At(cx, cz + 1) is { } south) ways.Add(Way(hall, south, cx, cz, 1));
        }
        return halls.Count > 0;
    }

    // How far past its outline any opening can lie: the two warps
    private const float WarpMargin = 1.42f * (UnderJungleConfig.WarpReach + UnderJungleConfig.FineWarpReach) + 2f;

    /// <summary>Whether a hall, pocket or way may open a column of the inclusive rectangle.</summary>
    internal static bool Touches(int minX, int minZ, int maxX, int maxZ)
    {
        for (var cx = CellOf(minX) - 1; cx <= CellOf(maxX) + 1; cx++)
        for (var cz = CellOf(minZ) - 1; cz <= CellOf(maxZ) + 1; cz++)
        {
            if (At(cx, cz) is not { } hall) continue;
            if (Reaches(hall.X, hall.Z, hall.Radius)) return true;
            foreach (var pocket in hall.Pockets)
                if (Reaches(pocket.X, pocket.Z, pocket.Radius)) return true;
            if (At(cx + 1, cz) is { } east && ReachesWay(Way(hall, east, cx, cz, 0))) return true;
            if (At(cx, cz + 1) is { } south && ReachesWay(Way(hall, south, cx, cz, 1))) return true;
        }
        return false;

        bool Reaches(float x, float z, float radius)
        {
            var dx = x - Math.Clamp(x, minX, maxX);
            var dz = z - Math.Clamp(z, minZ, maxZ);
            var reach = radius + WarpMargin;
            return dx * dx + dz * dz < reach * reach;
        }

        // The way as discs along its line, close enough together to cover it
        bool ReachesWay(in JungleWay way)
        {
            const int steps = 12;
            for (var i = 0; i <= steps; i++)
            {
                var t = i / (float)steps;
                if (Reaches(MathUtils.Lerp(way.X0, way.X1, t), MathUtils.Lerp(way.Z0, way.Z1, t),
                        way.HalfWidth * (1f + UnderJungleConfig.WayFlare)))
                    return true;
            }
            return false;
        }
    }

    /// <summary>The way from the hall of a cell to its neighbor's in the direction <paramref name="axis"/> (0 east, 1 south).</summary>
    private static JungleWay Way(JungleHall from, JungleHall to, int cellX, int cellZ, int axis)
    {
        var hash = SplitMix64.Mix(SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ WaySalt) + (ulong)axis);
        var pick = SplitMix64.Unit(hash, 0);
        var (half, height) = pick < UnderJungleConfig.NarrowShare
            ? (UnderJungleConfig.NarrowHalfWidth, UnderJungleConfig.NarrowHeight)
            : pick < UnderJungleConfig.NarrowShare + UnderJungleConfig.MiddlingShare
                ? (UnderJungleConfig.MiddlingHalfWidth, UnderJungleConfig.MiddlingHeight)
                : (UnderJungleConfig.BroadHalfWidth, UnderJungleConfig.BroadHeight);
        var vary = 0.9f + 0.3f * SplitMix64.Unit(hash, 1);
        return new JungleWay(from.X, from.Z, to.X, to.Z, half * vary, height * vary);
    }

    private static JungleHall? Build(int cellX, int cellZ)
    {
        const int span = UnderJungleConfig.CellSize - 2 * UnderJungleConfig.CellMargin;
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ HallSalt);
        var x = cellX * UnderJungleConfig.CellSize + UnderJungleConfig.CellMargin + SplitMix64.Unit(hash, 0) * span;
        var z = cellZ * UnderJungleConfig.CellSize + UnderJungleConfig.CellMargin + SplitMix64.Unit(hash, 1) * span;
        if (JungleAt(x, z) < UnderJungleConfig.CenterJungle) return null;

        var radius = MathUtils.Lerp(UnderJungleConfig.MinHallRadius, UnderJungleConfig.MaxHallRadius, SplitMix64.Unit(hash, 2));
        while (!RimIsJungle(x, z, radius))
        {
            radius *= UnderJungleConfig.ShrinkStep;
            if (radius < UnderJungleConfig.SmallestHallRadius) return null;
        }

        var reach = (int)MathF.Ceiling(radius);
        if (VolcanoSites.IntersectsOwnedBox((int)x - reach, UnderJungleField.LowestY, (int)z - reach, (int)x + reach,
                UnderJungleConfig.RoofLimitY, (int)z + reach))
            return null;

        var height = MathUtils.Lerp(UnderJungleConfig.MinHallHeight, UnderJungleConfig.MaxHallHeight, SplitMix64.Unit(hash, 3));
        return new JungleHall(x, z, radius, height, hash, Pockets(x, z, radius, hash));
    }

    // Side pockets spread round the wall, each reaching half its width into the rock
    private static JunglePocket[] Pockets(float x, float z, float radius, ulong hash)
    {
        const int spread = UnderJungleConfig.MaxPockets - UnderJungleConfig.MinPockets + 1;
        var pockets = new JunglePocket[UnderJungleConfig.MinPockets + (int)(SplitMix64.Unit(hash, 4) * spread)];
        var turn = SplitMix64.Unit(hash, 5);
        for (var i = 0; i < pockets.Length; i++)
        {
            var angle = (turn + (i + 0.6f * SplitMix64.Unit(hash, 10 + i)) / pockets.Length) * MathF.Tau;
            var size = MathUtils.Lerp(UnderJungleConfig.MinPocketRadius, UnderJungleConfig.MaxPocketRadius, SplitMix64.Unit(hash, 20 + i));
            var height = MathUtils.Lerp(UnderJungleConfig.MinPocketHeight, UnderJungleConfig.MaxPocketHeight, SplitMix64.Unit(hash, 30 + i));
            var reach = radius + size * 0.45f;
            pockets[i] = new JunglePocket(x + MathF.Cos(angle) * reach, z + MathF.Sin(angle) * reach, size, height);
        }
        return pockets;
    }

    private static bool RimIsJungle(float x, float z, float radius)
    {
        for (var i = 0; i < RimSamples; i++)
        {
            var angle = i * MathF.Tau / RimSamples;
            if (JungleAt(x + MathF.Cos(angle) * radius, z + MathF.Sin(angle) * radius) < UnderJungleConfig.RimJungle) return false;
        }
        return true;
    }

    // The smooth jungle weight, 0 over the sea
    private static float JungleAt(float x, float z)
    {
        BiomeClassifier.BiomeWeights(x, z, out _, out _, out _, out var jungle);
        return jungle;
    }
}
