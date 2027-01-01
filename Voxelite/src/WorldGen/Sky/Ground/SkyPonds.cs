using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// The small ponds in the tops of a Dynamic world's bigger islands and landmasses: a hashed spot of nearly level meadow
/// whose water stands at the lowest ground of the pond and the ring round it, so no pond can spill, whatever the land does.
/// An organic island's is dug into its built body (<see cref="TryDig"/>), a landmass's is part of its column rule
/// (<see cref="ShapeColumn"/>). They stay off an island that rolled a lake, an orchard or a ruin, off a landmass's middle
/// and its Lost Garden. Pure.
/// </summary>
internal static class SkyPonds
{
    private const int IslandRoll = 70;
    private const int LandSalt = 0x534B504F; // "SKPO"

    // How far past its radius a pond asks the ground: every neighbor of a water column lies within it
    private const float Ring = 1.5f;

    /// <summary>A landmass's pond: its middle, its radius and the row its water tops out in.</summary>
    internal sealed record Pond(int X, int Z, float Radius, int Level);

    private static readonly GenerationalCache<(SkyIsland Land, int X, int Z), Pond?> Cache =
        new(SkyGroundConfig.PondCacheCapacity, SkyGroundConfig.PondCacheGenerations);

    private static readonly Func<(SkyIsland Land, int X, int Z), Pond?> BuildFor = static key => Build(key.Land, key.X, key.Z);

    /// <summary>Drops every cached pond (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void ResetCache() => Cache.Clear();

    // How deep the pond is under its surface at (dx, dz) from its middle, 0 outside its bent outline
    private static int DepthAt(int x, int z, int dx, int dz, float radius)
    {
        var bend = 0.5f + 0.5f * SkyIslands.OutlineNoise.GetNoise((x + dx) * 2f, (z + dz) * 2f);
        var share = MathF.Sqrt(dx * dx + dz * dz) / (radius * (1f - 0.3f * bend));
        return share >= 1f ? 0 : 1 + (int)((SkyGroundConfig.PondDepth - 0.01f) * (1f - share * share));
    }

    // --- Organic islands ---

    /// <summary><paramref name="land"/> with a pond dug into it, or null when the island rolls none or has no room.</summary>
    internal static SkyIslandBody? TryDig(SkyIslandPlan plan, SkyIslandBody land)
    {
        if (plan.Tier >= SkyIslandBodyConfig.Tiers - 1 || plan.Rolled != SkyIslandFeature.None || land.Biome != SkyBiome.Meadow) return null;
        var hash = SplitMix64.Mix(plan.Hash + IslandRoll);
        if (SplitMix64.Unit(hash, 0) >= SkyGroundConfig.IslandPondChance) return null;
        var island = SkyIsland.Of(plan);
        if (RuinPlacement.SkyRuinRolls(island, RuinPlacement.SkyHash(island))) return null;

        for (var attempt = 0; attempt < SkyGroundConfig.PondTries; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt);
            var angle = SplitMix64.Unit(roll, 1) * MathF.Tau;
            var away = MathF.Sqrt(SplitMix64.Unit(roll, 2)) * plan.Size * 0.7f;
            var radius = RadiusOf(roll);
            if (TryDig(land, plan.X + (int)(MathF.Cos(angle) * away), plan.Z + (int)(MathF.Sin(angle) * away), radius) is { } pond) return pond;
        }

        return null;
    }

    private static float RadiusOf(ulong roll) =>
        MathUtils.Lerp(SkyGroundConfig.PondMinRadius, SkyGroundConfig.PondMaxRadius, SplitMix64.Unit(roll, 3));

    private static SkyIslandBody? TryDig(SkyIslandBody land, int x, int z, float radius)
    {
        var reach = (int)MathF.Ceiling(radius + Ring);
        int lowest = int.MaxValue, highest = int.MinValue;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (!InRing(dx, dz, radius)) continue;
            if (!land.TryTop(x + dx, z + dz, out var span) || span.Water != span.Top) return null;
            lowest = Math.Min(lowest, span.Top);
            highest = Math.Max(highest, span.Top);
            if (highest - lowest > SkyGroundConfig.PondMaxSlope) return null;
        }

        var tops = new Dictionary<(int, int), SkySpan>();
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (!InRing(dx, dz, radius)) continue;
            land.TryTop(x + dx, z + dz, out var span);
            // The rock under it holds the water in: the whole ring must be as thick as the pond is deep
            if (span.Bottom > lowest - SkyGroundConfig.PondDepth - 2) return null;
            var depth = DepthAt(x, z, dx, dz, radius);
            if (depth > 0) tops[(x + dx, z + dz)] = new SkySpan(span.Bottom, (short)(lowest - depth), (short)lowest);
        }

        return land.With(SkyIslandFeature.None, 0, 0, tops);
    }

    private static bool InRing(int dx, int dz, float radius) => dx * dx + dz * dz < (radius + Ring) * (radius + Ring);

    // --- Landmasses ---

    /// <summary>Sinks the pond of a landmass column's cell into it: <paramref name="top"/> becomes its bed and the result the
    /// row its water reaches, or <paramref name="top"/> as it was where there is none.</summary>
    internal static int ShapeColumn(in SkyIsland land, int x, int z, ref int top)
    {
        if (PondAt(land, CellOf(x), CellOf(z)) is not { } pond) return top;
        int dx = x - pond.X, dz = z - pond.Z;
        if (!InRing(dx, dz, pond.Radius)) return top;
        var depth = DepthAt(pond.X, pond.Z, dx, dz, pond.Radius);
        if (depth == 0) return top;
        top = pond.Level - depth;
        return pond.Level;
    }

    /// <summary>The pond of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) of <paramref name="land"/>, or null. A
    /// pond never leaves its cell.</summary>
    internal static Pond? PondAt(in SkyIsland land, int cellX, int cellZ) => Cache.GetOrAdd((land, cellX, cellZ), BuildFor);

    internal static int CellOf(int v) => (int)Math.Floor((double)v / SkyGroundConfig.PondCellBlocks);

    private static Pond? Build(in SkyIsland land, int cellX, int cellZ)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ (LandSalt + SkyLandmasses.SetOf(land)));
        if (SplitMix64.Unit(hash, 0) >= SkyGroundConfig.LandPondChance) return null;
        const int margin = (int)(SkyGroundConfig.PondMaxRadius + Ring) + 1;
        const int room = SkyGroundConfig.PondCellBlocks - 2 * margin;
        var radius = RadiusOf(hash);
        var x = cellX * SkyGroundConfig.PondCellBlocks + margin + (int)(SplitMix64.Unit(hash, 1) * room);
        var z = cellZ * SkyGroundConfig.PondCellBlocks + margin + (int)(SplitMix64.Unit(hash, 2) * room);
        if (MathF.Max(MathF.Abs(x - land.CenterX), MathF.Abs(z - land.CenterZ)) < SkyGroundConfig.PondCenterClearance) return null;
        if (SkyBiomes.At(x, z) != SkyBiome.Meadow || GardenPlacement.Covers(land, x, z, margin)) return null;

        var reach = (int)MathF.Ceiling(radius + Ring);
        // The middle first, then the ring's corners: most cells fail there, over open sky or on a slope
        int lowest = int.MaxValue, highest = int.MinValue;
        if (!Fits(land, x, z) || !Fits(land, x + reach - 1, z) || !Fits(land, x - reach + 1, z) || !Fits(land, x, z + reach - 1)
            || !Fits(land, x, z - reach + 1)) return null;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
            if (InRing(dx, dz, radius) && !Fits(land, x + dx, z + dz)) return null;
        return new Pond(x, z, radius, lowest);

        bool Fits(in SkyIsland on, int cx, int cz)
        {
            if (!SkyLandmasses.TryGetColumn(on, cx, cz, out var bottom, out var top)) return false;
            lowest = Math.Min(lowest, top);
            highest = Math.Max(highest, top);
            return highest - lowest <= SkyGroundConfig.PondMaxSlope && bottom <= lowest - SkyGroundConfig.PondMaxSlope - SkyGroundConfig.PondDepth - 2;
        }
    }
}
