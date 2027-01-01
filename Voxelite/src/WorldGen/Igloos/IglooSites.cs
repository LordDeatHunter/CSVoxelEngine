using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Igloos;

/// <summary>
/// Where the igloos stand: one hashed candidate per <see cref="IglooConfig.CellBlocks"/> cell, a pure function of
/// (cell, seed) like the battle towers (<see cref="TowerPlacement"/>). The hash rolls a few centers inside the cell
/// (kept far enough from its edges that two igloos never meet) and the first that fits wins: on the frozen wasteland,
/// or rarer on snowed-over taiga, on dry ground level over the hall's whole disc (so never across a frost crack, a
/// pond or a slope), its tunnel's mouth at the hall's level, clear of the other surface structures and the cloud slab.
/// The verdict is cached (<see cref="GenerationalCache{TKey, TValue}"/>); every chunk an igloo crosses finds the same
/// <see cref="IglooSite"/> and copies its own part of its blueprint. The far LOD shows none.
/// </summary>
public static class IglooSites
{
    // The next structure salt after the battle towers' 0x5E7F
    private const int Salt = 0x5E80;
    private const int Cell = IglooConfig.CellBlocks;
    private const int Reach = IglooConfig.Reach;

    // How far a center keeps from its cell's edges: the reach and a column of slack
    private const int Margin = Reach + 1;

    private static readonly GenerationalCache<(int X, int Z), IglooSite?> Cache =
        new(IglooConfig.SiteCacheCapacity, IglooConfig.SiteCacheGenerations);

    // A static field, not a lambda at the call site: a closure would allocate on every call
    private static readonly Func<(int X, int Z), IglooSite?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The igloo cell world column coordinate <paramref name="v"/> lies in.</summary>
    internal static int CellOf(int v) => (int)Math.Floor((double)v / Cell);

    /// <summary>The igloo of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>), or false when it holds none.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out IglooSite site)
    {
        site = null!;
        if (!IglooConfig.Enabled) return false;
        var built = Cache.GetOrAdd((cellX, cellZ), BuildFor);
        if (built == null) return false;
        site = built;
        return true;
    }

    private static IglooSite? Build(int cellX, int cellZ)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        var span = (ulong)(Cell - 2 * Margin);
        for (var attempt = 0; attempt < IglooConfig.SiteAttempts; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt * 31UL);
            var cx = cellX * Cell + Margin + (int)(SplitMix64.Mix(roll + 1) % span);
            var cz = cellZ * Cell + Margin + (int)(SplitMix64.Mix(roll + 2) % span);
            if (TryFit(cellX, cellZ, cx, cz, hash, roll, out var site)) return site;
        }
        return null;
    }

    private static bool TryFit(int cellX, int cellZ, int cx, int cz, ulong hash, ulong roll, out IglooSite? site)
    {
        site = null;
        var biome = TerrainGenerator.BiomeAt(cx, cz);
        var chance = biome switch
        {
            Biome.Frozen => IglooConfig.FrozenChance,
            Biome.Taiga => IglooConfig.TaigaChance,
            _ => 0f,
        };
        // The cell's one chance roll, so trying more centers never makes a biome's igloos more common than its chance
        if (SplitMix64.Unit(hash, 0) >= chance) return false;

        var ground = RuinPlacement.HeightAt(cx, cz);
        if (TerrainGenerator.IsWaterColumn(cx, cz, ground)) return false;
        if (biome == Biome.Taiga && !SnowGenerator.HasSnow(cx, cz, SnowGenerator.ColdWeightAt(cx, cz, ground))) return false;

        var radius = IglooConfig.MinRadius
                     + (int)(SplitMix64.Unit(roll, 3) * (IglooConfig.MaxRadius - IglooConfig.MinRadius + 1));
        radius = Math.Clamp(radius, IglooConfig.MinRadius, IglooConfig.MaxRadius);
        if (!SurfaceClearance.Allows(ground, radius + 1)) return false;
        if (!GroundIsLevelAndDry(cx, cz, ground, radius + IglooConfig.LevelMargin)) return false;

        var length = IglooConfig.TunnelMinLength
                     + (int)(SplitMix64.Unit(roll, 4) * (IglooConfig.TunnelMaxLength - IglooConfig.TunnelMinLength + 1));
        length = Math.Clamp(length, IglooConfig.TunnelMinLength, IglooConfig.TunnelMaxLength);
        if (!TryFaceTunnel(cx, cz, ground, radius, length, (int)(SplitMix64.Mix(roll + 5) & 3), out var entrance)) return false;

        if (FeatureExclusion.Intersects(cx - Reach, cz - Reach, cx + Reach, cz + Reach)) return false;
        // A hot spring's bowl is no ground for a hall, a side dome or a tunnel
        if (WorldFeatureConfig.HotSpringsEnabled
            && HotSpringGenerator.Meets(cx - Reach, cz - Reach, cx + Reach, cz + Reach)) return false;
        if (SurfaceStructureFootprints.MeetsOthers(cx - Reach, cz - Reach, cx + Reach, cz + Reach)) return false;

        var (ox, oz) = IglooSite.DirectionOf(entrance);
        var (lx, lz) = (oz, -ox);
        var sideDomes = 0;
        for (var side = 0; side < 2; side++)
        {
            if (SplitMix64.Unit(roll, 6 + side) >= IglooConfig.SideDomeChance) continue;
            var sign = side == 0 ? 1 : -1;
            var far = radius + IglooConfig.SideDomeOffset;
            if (GroundIsLevelAndDry(cx + lx * sign * far, cz + lz * sign * far, ground, IglooConfig.SideDomeRadius, ground))
                sideDomes |= 1 << side;
        }
        var cellar = radius >= IglooConfig.CellarMinRadius && SplitMix64.Unit(roll, 8) < IglooConfig.CellarChance;
        var livedIn = SplitMix64.Unit(roll, 9) < IglooConfig.LivedInChance;
        site = new IglooSite(cellX, cellZ, cx, cz, ground, radius, entrance, length, sideDomes, cellar, livedIn, roll);
        return true;
    }

    // The first of the four ways, starting from the rolled one, whose tunnel mouth and approach lie at the hall's level
    // and dry: the mouth is never buried in a bank or left hanging over a drop
    private static bool TryFaceTunnel(int cx, int cz, int ground, int radius, int length, int first, out int entrance)
    {
        for (var turn = 0; turn < 4; turn++)
        {
            entrance = (first + turn) & 3;
            var (ox, oz) = IglooSite.DirectionOf(entrance);
            var fits = true;
            for (var t = radius + 1; t <= radius + length + IglooConfig.TunnelApproach && fits; t++)
            {
                var h = RuinPlacement.HeightAt(cx + ox * t, cz + oz * t);
                fits = Math.Abs(h - ground) <= 1 && !TerrainGenerator.IsWaterColumn(cx + ox * t, cz + oz * t, h);
            }
            if (fits) return true;
        }
        entrance = 0;
        return false;
    }

    private static bool GroundIsLevelAndDry(int cx, int cz, int ground, int radius) =>
        GroundIsLevelAndDry(cx, cz, ground, radius, RuinPlacement.HeightAt(cx, cz));

    // Every sampled column of the disc within MaxStep of the hall's ground, and dry
    private static bool GroundIsLevelAndDry(int cx, int cz, int ground, int radius, int centerGround)
    {
        if (Math.Abs(centerGround - ground) > IglooConfig.MaxStep) return false;
        for (var dx = -radius; dx <= radius; dx += IglooConfig.SampleStep)
        for (var dz = -radius; dz <= radius; dz += IglooConfig.SampleStep)
        {
            if (dx * dx + dz * dz > radius * radius + radius) continue;
            var h = RuinPlacement.HeightAt(cx + dx, cz + dz);
            if (Math.Abs(h - ground) > IglooConfig.MaxStep || TerrainGenerator.IsWaterColumn(cx + dx, cz + dz, h))
                return false;
        }
        return true;
    }

    private static bool BoxMeets(IglooSite site, int minX, int minZ, int maxX, int maxZ) =>
        site.CenterX + Reach >= minX && site.CenterX - Reach <= maxX
        && site.CenterZ + Reach >= minZ && site.CenterZ - Reach <= maxZ;

    /// <summary>The igloo whose footprint box holds column (<paramref name="x"/>, <paramref name="z"/>), or false.</summary>
    public static bool TryFindAt(int x, int z, out IglooSite site) =>
        TryGetSite(CellOf(x), CellOf(z), out site) && BoxMeets(site, x, z, x, z);

    /// <summary>The igloo nearest column (<paramref name="x"/>, <paramref name="z"/>) among the igloo cells within
    /// <paramref name="rings"/> rings of that column's own, or false when none of them holds one.</summary>
    public static bool TryFindNearest(int x, int z, int rings, out IglooSite site)
    {
        site = null!;
        if (!IglooConfig.Enabled) return false;
        var best = double.MaxValue;
        for (var cellX = CellOf(x) - rings; cellX <= CellOf(x) + rings; cellX++)
        for (var cellZ = CellOf(z) - rings; cellZ <= CellOf(z) + rings; cellZ++)
        {
            if (!TryGetSite(cellX, cellZ, out var candidate)) continue;
            var dx = (double)candidate.CenterX - x;
            var dz = (double)candidate.CenterZ - z;
            if (dx * dx + dz * dz >= best) continue;
            best = dx * dx + dz * dz;
            site = candidate;
        }
        return site != null;
    }

    /// <summary>Whether any igloo's footprint box overlaps the box <paramref name="minX"/>..<paramref name="maxX"/>,
    /// <paramref name="minZ"/>..<paramref name="maxZ"/>.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!IglooConfig.Enabled) return false;
        // A center keeps Margin from its cell's edges, so an igloo only reaches columns of its own cell
        for (var cellX = CellOf(minX); cellX <= CellOf(maxX); cellX++)
        for (var cellZ = CellOf(minZ); cellZ <= CellOf(maxZ); cellZ++)
            if (TryGetSite(cellX, cellZ, out var site) && BoxMeets(site, minX, minZ, maxX, maxZ))
                return true;
        return false;
    }

    /// <summary>The highest <see cref="IglooSite.TopY"/> of the igloos whose footprint box overlaps the chunk column at
    /// (<paramref name="worldX0"/>, <paramref name="worldZ0"/>), or <see cref="int.MinValue"/>.</summary>
    internal static int TopReaching(int worldX0, int worldZ0)
    {
        var top = int.MinValue;
        var maxX = worldX0 + Chunk.Size - 1;
        var maxZ = worldZ0 + Chunk.Size - 1;
        for (var cellX = CellOf(worldX0); cellX <= CellOf(maxX); cellX++)
        for (var cellZ = CellOf(worldZ0); cellZ <= CellOf(maxZ); cellZ++)
            if (TryGetSite(cellX, cellZ, out var site) && BoxMeets(site, worldX0, worldZ0, maxX, maxZ))
                top = Math.Max(top, site.TopY);
        return top;
    }

    /// <summary>The world-y band <see cref="Stamp"/> can write: from a cellar under the lowest ground in reach to a
    /// dome over the tallest.</summary>
    internal static StampBand Band(int neighborhoodMinHeight, int neighborhoodMaxHeight) =>
        new(neighborhoodMinHeight - IglooConfig.CellarDepth, neighborhoodMaxHeight + IglooConfig.MaxRadius);

    /// <summary>Stamps the part of every igloo that reaches the chunk whose minimum corner is
    /// (<paramref name="worldX0"/>, <paramref name="worldY0"/>, <paramref name="worldZ0"/>): only that chunk's own
    /// cells, so no igloo ever writes across a chunk border.</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        var maxX = worldX0 + Chunk.Size - 1;
        var maxZ = worldZ0 + Chunk.Size - 1;
        for (var cellX = CellOf(worldX0); cellX <= CellOf(maxX); cellX++)
        for (var cellZ = CellOf(worldZ0); cellZ <= CellOf(maxZ); cellZ++)
        {
            if (!TryGetSite(cellX, cellZ, out var site) || !BoxMeets(site, worldX0, worldZ0, maxX, maxZ)) continue;
            if (site.TopY < worldY0 || site.BottomY > worldY0 + Chunk.Size - 1) continue;
            StampSite(blocks, ref state, worldX0, worldY0, worldZ0, site);
        }
    }

    private static void StampSite(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0, IglooSite site)
    {
        var plan = site.Blueprint;
        var x0 = Math.Max(worldX0, site.CenterX - Reach);
        var x1 = Math.Min(worldX0 + Chunk.Size - 1, site.CenterX + Reach);
        var z0 = Math.Max(worldZ0, site.CenterZ - Reach);
        var z1 = Math.Min(worldZ0 + Chunk.Size - 1, site.CenterZ + Reach);
        var y0 = Math.Max(worldY0, site.BottomY);
        var y1 = Math.Min(worldY0 + Chunk.Size - 1, site.TopY);
        for (var y = y0; y <= y1; y++)
        for (var z = z0; z <= z1; z++)
        for (var x = x0; x <= x1; x++)
        {
            var (id, cellState) = plan.At(x - site.CenterX, y - site.Ground, z - site.CenterZ);
            if (id == IglooBlueprint.Keep) continue;
            StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0), id, cellState);
        }
    }
}
