using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Cenotes: a round sinkhole in the jungle or the savanna (Dynamic worlds only), its rim a lip that overhangs the pit
/// widening under it, dropping <see cref="WorldFeatureConfig.CenoteMinDepth"/>..<see cref="WorldFeatureConfig.CenoteMaxDepth"/>
/// rows to a clear pool sealed in stone over a sand floor, vines hanging from under the lip and lily pads afloat. Decided
/// per 2^<see cref="WorldFeatureConfig.CenoteCellShift"/>-block cell from a pure hash of (cell, seed): the center (jittered
/// in the cell), the radius, the depth and the pool's depth; a site stands only on dry, flat ground (its rim ring within
/// <see cref="WorldFeatureConfig.CenoteMaxStep"/> of the center) clear of the <see cref="FeatureExclusion"/> footprints. The
/// shape is cut from the center's ground, so every chunk the pit crosses stamps the same cells, and no tree is planted
/// within <see cref="WorldFeatureConfig.CenoteTreeMargin"/> of it (<see cref="IsNear"/>). The far LOD shows the uncut
/// ground. GL-free and pure.
/// </summary>
public static class CenoteGenerator
{
    private const int Salt = 0x5E84;
    // Rows over the center's ground the cut clears (the rim's grass and plants)
    private const int Headroom = 3;
    // Rows of the rim's lip before the pit widens under it
    private const int LipRows = 3;
    // How far the pit widens under the lip, and how fast (columns per row)
    private const float Bulge = 2f;
    private const float BulgePerRow = 0.5f;

    private static readonly ushort Water = ContentRegistry.RequireBlock("water").Id;
    private static readonly ushort Stone = ContentRegistry.RequireBlock("stone").Id;
    private static readonly ushort Sand = ContentRegistry.RequireBlock("sand").Id;
    private static readonly ushort Vine = ContentRegistry.RequireBlock("jungle_vine").Id;
    private static readonly ushort LilyPad = ContentRegistry.RequireBlock("lily_pad").Id;

    /// <summary>One cenote: its center column and ground, its radius at the rim, the water's top row and the pool's floor row.</summary>
    public readonly record struct Site(int X, int Z, int Ground, int Radius, int WaterTop, int PoolFloor, ulong Hash);

    private static readonly GenerationalCache<(int X, int Z), Site?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), Site?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    // The farthest a cenote's cells (its widened pool and seal) reach from its center
    private const int Reach = WorldFeatureConfig.CenoteMaxRadius + 4;

    /// <summary>The cenote cell (cellX, cellZ) holds, or null.</summary>
    public static Site? SiteOf(int cellX, int cellZ) =>
        WorldSeed.Profile == WorldGenProfile.Dynamic && WorldFeatureConfig.CenotesEnabled ? Cache.GetOrAdd((cellX, cellZ), BuildFor) : null;

    /// <summary>Whether column (x, z) lies within <see cref="WorldFeatureConfig.CenoteTreeMargin"/> of a cenote's rim, where
    /// no tree is planted.</summary>
    public static bool IsNear(int x, int z)
    {
        const int shift = WorldFeatureConfig.CenoteCellShift;
        const int reach = WorldFeatureConfig.CenoteMaxRadius + WorldFeatureConfig.CenoteTreeMargin;
        for (var cx = (x - reach) >> shift; cx <= (x + reach) >> shift; cx++)
        for (var cz = (z - reach) >> shift; cz <= (z + reach) >> shift; cz++)
        {
            if (SiteOf(cx, cz) is not { } site) continue;
            var r = site.Radius + WorldFeatureConfig.CenoteTreeMargin;
            if ((x - site.X) * (x - site.X) + (z - site.Z) * (z - site.Z) <= r * r) return true;
        }
        return false;
    }

    /// <summary>The world-y band <see cref="Stamp"/> can write over a chunk column: from the deepest pool's sealed floor
    /// under the lowest ground up to the headroom over the highest (a site's ground lies within its step of every column
    /// over it).</summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(column.MinHeight - WorldFeatureConfig.CenoteMaxStep - WorldFeatureConfig.CenoteMaxDepth
            - WorldFeatureConfig.CenoteMaxPoolDepth - 2, column.MaxHeight + WorldFeatureConfig.CenoteMaxStep + Headroom);

    /// <summary>Cuts every cenote reaching the chunk whose minimum corner is (worldX0, worldY0, worldZ0).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        const int shift = WorldFeatureConfig.CenoteCellShift;
        for (var cx = (worldX0 - Reach) >> shift; cx <= (worldX0 + Chunk.Size - 1 + Reach) >> shift; cx++)
        for (var cz = (worldZ0 - Reach) >> shift; cz <= (worldZ0 + Chunk.Size - 1 + Reach) >> shift; cz++)
        {
            if (SiteOf(cx, cz) is not { } site) continue;
            if (site.X + Reach < worldX0 || site.X - Reach >= worldX0 + Chunk.Size || site.Z + Reach < worldZ0
                || site.Z - Reach >= worldZ0 + Chunk.Size)
                continue;
            for (var x = Math.Max(site.X - Reach, worldX0); x <= Math.Min(site.X + Reach, worldX0 + Chunk.Size - 1); x++)
            for (var z = Math.Max(site.Z - Reach, worldZ0); z <= Math.Min(site.Z + Reach, worldZ0 + Chunk.Size - 1); z++)
            for (var y = Math.Max(site.PoolFloor - 1, worldY0); y <= Math.Min(site.Ground + Headroom, worldY0 + Chunk.Size - 1); y++)
            {
                var id = CellAt(site, x, y, z);
                if (id is not { } block) continue;
                StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0), block, 0);
            }
        }
    }

    /// <summary>The block <paramref name="site"/> writes at world (x, y, z), or null where it leaves the world alone.</summary>
    public static ushort? CellAt(Site site, int x, int y, int z)
    {
        var dx = x - site.X;
        var dz = z - site.Z;
        var d = MathF.Sqrt(dx * dx + dz * dz);
        var below = site.Ground - y;
        var open = OpenRadius(site, below);
        if (y > site.WaterTop)
        {
            if (d > open + 0.5f) return null;
            if (y == site.WaterTop + 1 && IsPad(site, x, z, d, open)) return LilyPad;
            return IsVine(site, x, y, z, d) ? Vine : BlockType.Air;
        }

        // The pool: water inside the pit's widest reach, sealed by a ring of stone round it and a sand floor under it
        if (y < site.PoolFloor - 1) return null;
        var pool = site.Radius + Bulge;
        if (d <= pool + 0.5f) return y < site.PoolFloor ? Sand : Water;
        return d <= pool + 1.9f ? Stone : null;
    }

    // The pit's radius at a row so many below the center's ground: the rim's lip, then widening under it to the full bulge
    private static float OpenRadius(Site site, int below) =>
        below < LipRows ? site.Radius : site.Radius + MathF.Min(Bulge, (below - LipRows + 1) * BulgePerRow);

    // A few strands hang from the rock of the lip: in the ring just outside its opening (so the lip's rock is over the
    // top cell) at a hashed bearing each, down a hashed length that stops short of the water
    private static bool IsVine(Site site, int x, int y, int z, float d)
    {
        if (d <= site.Radius + 0.5f || d > site.Radius + 1.25f) return false;
        var below = site.Ground - y;
        if (below < LipRows) return false;
        var bearing = MathF.Atan2(z - site.Z, x - site.X);
        var longest = Math.Max(3, site.Ground - site.WaterTop - LipRows - 2);
        for (var i = 0; i < WorldFeatureConfig.CenoteVineStrands; i++)
        {
            var at = SplitMix64.Unit(site.Hash, 10 + i) * MathF.Tau;
            var gap = MathF.Abs(MathF.IEEERemainder(bearing - at, MathF.Tau));
            if (gap * d > 0.75f) continue;
            var length = 3 + (int)(SplitMix64.Unit(site.Hash, 30 + i) * (longest - 2));
            return below - LipRows < length;
        }
        return false;
    }

    private static bool IsPad(Site site, int x, int z, float d, float open) =>
        d < open - 1f && SplitMix64.Unit(SplitMix64.Hash(x, z, (int)site.Hash), 0) < WorldFeatureConfig.CenoteLilyPadShare;

    private static Site? Build(int cellX, int cellZ)
    {
        const int shift = WorldFeatureConfig.CenoteCellShift;
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= WorldFeatureConfig.CenoteChance) return null;
        var span = (ulong)((1 << shift) - 2 * Reach);
        var x = (cellX << shift) + Reach + (int)(SplitMix64.Mix(hash + 1) % span);
        var z = (cellZ << shift) + Reach + (int)(SplitMix64.Mix(hash + 2) % span);
        if (TerrainGenerator.BiomeAt(x, z) is not (Biome.Jungle or Biome.Savanna)) return null;

        var radius = WorldFeatureConfig.CenoteMinRadius
                     + (int)(SplitMix64.Unit(hash, 3) * (WorldFeatureConfig.CenoteMaxRadius - WorldFeatureConfig.CenoteMinRadius + 1));
        if (FeatureExclusion.IntersectsDisc(x, z, radius + 4)) return null;
        var ground = RuinPlacement.HeightAt(x, z);
        if (TerrainGenerator.IsWaterColumn(x, z, ground)) return null;
        // Flat and dry round the rim: the cut is taken from the center's ground
        for (var i = 0; i < 12; i++)
        {
            var angle = i * MathF.Tau / 12f;
            for (var r = radius - 2; r <= radius + 4; r += 3)
            {
                var sx = x + (int)MathF.Round(MathF.Cos(angle) * r);
                var sz = z + (int)MathF.Round(MathF.Sin(angle) * r);
                var h = RuinPlacement.HeightAt(sx, sz);
                if (Math.Abs(h - ground) > WorldFeatureConfig.CenoteMaxStep || TerrainGenerator.IsWaterColumn(sx, sz, h))
                    return null;
            }
        }

        var depth = WorldFeatureConfig.CenoteMinDepth
                    + (int)(SplitMix64.Unit(hash, 4) * (WorldFeatureConfig.CenoteMaxDepth - WorldFeatureConfig.CenoteMinDepth + 1));
        var pool = WorldFeatureConfig.CenoteMinPoolDepth
                   + (int)(SplitMix64.Unit(hash, 5) * (WorldFeatureConfig.CenoteMaxPoolDepth - WorldFeatureConfig.CenoteMinPoolDepth + 1));
        var waterTop = ground - depth;
        return new Site(x, z, ground, radius, waterTop, waterTop - pool + 1, hash);
    }
}
