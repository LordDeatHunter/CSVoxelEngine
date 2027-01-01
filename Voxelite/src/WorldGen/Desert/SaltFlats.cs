using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Desert;

/// <summary>
/// The desert's salt flats: rare small <see cref="SaltFlat"/>s, at most one per 2^<see cref="SaltFlatConfig.CellShift"/>-block
/// cell, rolled from a pure hash of (cell, seed) and cached per cell, so the heightmap, the stamp, the far LOD and
/// <c>/locate salt_flat</c> all read the same site. A site stands well inside a desert, on dry ground level enough for its
/// bank (it shrinks to fit), clear of the desert's other landmarks (<see cref="DesertLandmarks"/>) and of the oil pools; its
/// footprint never leaves its own cell. The pan is <c>salt_flat</c>, and <see cref="SaltFlatConfig.CrustChance"/> of its
/// columns wear a <c>lithium_crust</c>, which the pan grows back once it is scraped off (<see
/// cref="Content.Blocks.RandomTickKind.GrowCrust"/>). Dynamic worlds only.
/// </summary>
public static class SaltFlats
{
    private const int Salt = 0x5A17;
    private const int CrustSalt = 0x5A18;
    private const float ShrinkStep = 0.8f;

    private static readonly int MaxReach = SaltFlat.ReachOf(SaltFlatConfig.MaxRadius);

    /// <summary>The pan's block.</summary>
    public static readonly ushort PanBlock = ContentRegistry.RequireBlock("salt_flat").Id;

    /// <summary>The lithium crust lying on it.</summary>
    public static readonly ushort CrustBlock = ContentRegistry.RequireBlock("lithium_crust").Id;

    private static readonly GenerationalCache<(int X, int Z), SaltFlat?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), SaltFlat?> BuildFor = static cell => Build(cell.X, cell.Z);

    /// <summary>Whether this world lays salt flats: a Dynamic one with the feature switched on.</summary>
    public static bool Active => SaltFlatConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached flat (<see cref="WorldSeed.Apply(int, WorldGenProfile)"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The flat the cell (cellX, cellZ) holds, or null. A pure function of the cell and the seed.</summary>
    public static SaltFlat? SiteInCell(int cellX, int cellZ) => Active ? Cache.GetOrAdd((cellX, cellZ), BuildFor) : null;

    /// <summary>The flat whose footprint (pan and bank) holds the column (x, z), if any.</summary>
    public static bool TryGetSite(int x, int z, out SaltFlat site)
    {
        site = SiteInCell(x >> SaltFlatConfig.CellShift, z >> SaltFlatConfig.CellShift)!;
        return site != null && site.InFootprint(x, z);
    }

    /// <summary><see cref="TryGetSite"/>, but never a flat a desert hollow swallows (<see cref="OilPools.TryGetWritten"/>).</summary>
    public static bool TryGetWritten(int x, int z, out SaltFlat site) => TryGetSite(x, z, out site) && !InHollow(site);

    /// <summary>Whether any flat's footprint can meet the inclusive world box: a chunk column it is false for asks none of its
    /// columns, and a feature that must keep off a flat asks it once.</summary>
    public static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        const int shift = SaltFlatConfig.CellShift;
        for (var cellX = minX >> shift; cellX <= maxX >> shift; cellX++)
        for (var cellZ = minZ >> shift; cellZ <= maxZ >> shift; cellZ++)
            if (SiteInCell(cellX, cellZ) is { } site && site.X + site.Reach >= minX && site.X - site.Reach <= maxX
                && site.Z + site.Reach >= minZ && site.Z - site.Reach <= maxZ) return true;
        return false;
    }

    /// <summary>The flat nearest column (x, z) among the cells within <paramref name="rings"/> rings of its own, or false when
    /// none of them holds one (every world but a Dynamic one).</summary>
    public static bool TryFindNearest(int x, int z, int rings, out SaltFlat site)
    {
        site = null!;
        const int shift = SaltFlatConfig.CellShift;
        var best = double.MaxValue;
        for (var cellX = (x >> shift) - rings; cellX <= (x >> shift) + rings; cellX++)
        for (var cellZ = (z >> shift) - rings; cellZ <= (z >> shift) + rings; cellZ++)
        {
            if (SiteInCell(cellX, cellZ) is not { } flat || InHollow(flat)) continue;
            var (dx, dz) = ((double)flat.X - x, (double)flat.Z - z);
            if (dx * dx + dz * dz >= best) continue;
            best = dx * dx + dz * dz;
            site = flat;
        }
        return site != null;
    }

    /// <summary>Turns the top <see cref="SaltFlatConfig.Depth"/> cells of every pan column in the chunk to salt, and sets the
    /// lithium crusts on them unless <paramref name="crusts"/> is false (the far LOD, where one would not show). A cell a cave
    /// opened stays open, and no crust lies over it. Writes only this chunk's own cells.</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0, bool crusts = true)
    {
        if (!Meets(worldX0, worldZ0, worldX0 + Chunk.SizeMask, worldZ0 + Chunk.SizeMask)) return;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var (wx, wz) = (worldX0 + x, worldZ0 + z);
            if (!TryGetWritten(wx, wz, out var site) || !site.IsPan(wx, wz)) continue;
            var top = site.Level - worldY0;
            for (var y = Math.Max(0, top - SaltFlatConfig.Depth + 1); y <= Math.Min(top, Chunk.Size - 1); y++)
            {
                var i = Chunk.Idx(x, y, z);
                if (BlockType.IsSolid(blocks[i])) blocks[i] = PanBlock;
            }
            // A pan's top row and the crusts over it always lie in one chunk (SaltFlat.TryFit)
            if (!crusts || (uint)top >= Chunk.Size - 1 || !HasCrust(wx, wz)) continue;
            var over = Chunk.Idx(x, top + 1, z);
            if (blocks[over] == BlockType.Air && blocks[Chunk.Idx(x, top, z)] == PanBlock) blocks[over] = CrustBlock;
        }
    }

    /// <summary>Whether a fresh pan's column (x, z) wears a crust.</summary>
    public static bool HasCrust(int x, int z) =>
        SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ CrustSalt), 0) < SaltFlatConfig.CrustChance;

    // Whether a desert hollow swallows the flat
    private static bool InHollow(SaltFlat flat) =>
        DesertHollowSites.Meets(flat.X - flat.Reach, flat.Z - flat.Reach, flat.X + flat.Reach, flat.Z + flat.Reach);

    // A cell's flat: the first of its rolled spots that takes one
    private static SaltFlat? Build(int cellX, int cellZ)
    {
        var h = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(h, 0) >= SaltFlatConfig.Chance) return null;
        var span = (ulong)((1 << SaltFlatConfig.CellShift) - 2 * MaxReach);
        for (var attempt = 0; attempt < SaltFlatConfig.Tries; attempt++)
        {
            var spot = SplitMix64.Mix(h + (ulong)attempt + 1);
            var x = (cellX << SaltFlatConfig.CellShift) + MaxReach + (int)(SplitMix64.Mix(spot + 1) % span);
            var z = (cellZ << SaltFlatConfig.CellShift) + MaxReach + (int)(SplitMix64.Mix(spot + 2) % span);
            if (BuildAt(x, z, spot) is { } flat) return flat;
        }
        return null;
    }

    // The flat centered on (x, z), a footprint's reach inside its cell: deep in a desert, on open dry ground, shrunk until the
    // ground is level enough round it
    private static SaltFlat? BuildAt(int x, int z, ulong h)
    {
        if (TerrainGenerator.BiomeWeights(x, z, out _, out var desertWeight) != Biome.Desert
            || desertWeight < SaltFlatConfig.MinDesertWeight || !BowlPool.IsDryLand(x, z)) return null;

        var radius = MathUtils.Lerp(SaltFlatConfig.MinRadius, SaltFlatConfig.MaxRadius, SplitMix64.Unit(h, 3));
        var reach = SaltFlat.ReachOf(radius);
        if (DesertLandmarks.Crowd(x, z, reach) || OilPools.Meets(x - reach, z - reach, x + reach, z + reach)) return null;

        // Cheap first: the rim of the smallest pan already too steep, or wet, spares measuring the footprint
        var near = SaltFlat.ReachOf(SaltFlatConfig.MinRadius) / 2;
        var (low, high) = (float.MaxValue, float.MinValue);
        for (var dx = -near; dx <= near; dx += near)
        for (var dz = -near; dz <= near; dz += near)
        {
            if (!BowlPool.IsDryLand(x + 2 * dx, z + 2 * dz)) return null;
            var height = TerrainGenerator.LandHeight(x + dx, z + dz, out _, out _, out _, out _);
            (low, high) = (MathF.Min(low, height), MathF.Max(high, height));
        }
        if (high - low > 2f * SaltFlatConfig.BankWidth * SaltFlatConfig.BankSlope) return null;

        // Every size reads the same ground, so it is measured once
        var side = 2 * reach + 1;
        var heights = new float[side * side];
        Array.Fill(heights, float.NaN);
        float Ground(int gx, int gz)
        {
            ref var height = ref heights[(gx - x + reach) * side + gz - z + reach];
            if (float.IsNaN(height)) height = TerrainGenerator.LandHeight(gx, gz, out _, out _, out _, out _);
            return height;
        }

        for (; radius >= SaltFlatConfig.MinRadius; radius *= ShrinkStep)
        {
            var flat = new SaltFlat(x, z, h, radius);
            if (flat.TryFit(Ground)) return flat;
        }
        return null;
    }
}
