using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Coast.Wrecks;

/// <summary>
/// Where the shipwrecks lie: one hashed candidate per <see cref="ShipwreckConfig.CellBlocks"/> cell, a pure function of
/// (cell, seed) like the igloos (<see cref="Igloos.IglooSites"/>). A cell that rolls one tries a few dozen centers and
/// keeps the first on a wide beach (<see cref="WideBeaches"/>) low by the tide line, on dry, level sand under the whole
/// hull, off every river mouth and every other surface structure. Cached; every chunk a wreck crosses finds the same
/// <see cref="ShipwreckSite"/> and copies its own part of its blueprint. The far LOD shows none.
/// </summary>
public static class ShipwreckSites
{
    // The next structure salt after the ents' 0x5E8A
    private const int Salt = 0x5E8B;
    private const int Cell = ShipwreckConfig.CellBlocks;
    private const int Reach = ShipwreckConfig.Reach;

    // How far a center keeps from its cell's edges: the reach and a column of slack
    private const int Margin = Reach + 1;

    private static readonly GenerationalCache<(int X, int Z), ShipwreckSite?> Cache =
        new(ShipwreckConfig.SiteCacheCapacity, ShipwreckConfig.SiteCacheGenerations);

    // A static field, not a lambda at the call site: a closure would allocate on every call
    private static readonly Func<(int X, int Z), ShipwreckSite?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    internal static int CellOf(int v) => (int)Math.Floor((double)v / Cell);

    /// <summary>The wreck of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>), or false when it holds none.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out ShipwreckSite site)
    {
        site = null!;
        if (!ShipwreckConfig.Enabled || WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        // The cell's one chance roll first: most cells never cost a cache entry
        if (SplitMix64.Unit(HashOf(cellX, cellZ), 0) >= ShipwreckConfig.Chance) return false;
        var built = Cache.GetOrAdd((cellX, cellZ), BuildFor);
        if (built == null) return false;
        site = built;
        return true;
    }

    private static ulong HashOf(int cellX, int cellZ) =>
        SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);

    private static ShipwreckSite? Build(int cellX, int cellZ)
    {
        var hash = HashOf(cellX, cellZ);
        const ulong span = Cell - 2 * Margin;
        for (var attempt = 0; attempt < ShipwreckConfig.SiteAttempts; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt * 31UL);
            var cx = cellX * Cell + Margin + (int)(SplitMix64.Mix(roll + 1) % span);
            var cz = cellZ * Cell + Margin + (int)(SplitMix64.Mix(roll + 2) % span);
            if (TryFit(cx, cz, roll, out var site)) return site;
        }
        return null;
    }

    private static bool TryFit(int cx, int cz, ulong roll, out ShipwreckSite? site)
    {
        site = null;
        // The cheap test first: almost every center lies off every beach
        if (TerrainGenerator.BiomeAt(cx, cz) != Biome.Beach) return false;
        var ground = RuinPlacement.HeightAt(cx, cz);
        if (ground > WorldGenerationConfig.SeaLevel + ShipwreckConfig.MaxGround) return false;

        // The whole end points inland: down the ocean weight's fall, on the nearest of the four ways
        const int probe = 24;
        var slopeX = OceanAt(cx - probe, cz) - OceanAt(cx + probe, cz);
        var slopeZ = OceanAt(cx, cz - probe) - OceanAt(cx, cz + probe);
        var inland = MathF.Abs(slopeX) > MathF.Abs(slopeZ) ? slopeX > 0f ? 3 : 2 : slopeZ > 0f ? 1 : 0;

        if (!LiesLevel(cx, cz, ground, inland)) return false;
        if (FeatureExclusion.Intersects(cx - Reach, cz - Reach, cx + Reach, cz + Reach)
            || SurfaceStructureFootprints.MeetsOthers(cx - Reach, cz - Reach, cx + Reach, cz + Reach)) return false;
        for (var dx = -Reach; dx <= Reach; dx += Reach)
        for (var dz = -Reach; dz <= Reach; dz += Reach)
            if (WaterBodies.InRiverMouth(cx + dx, cz + dz)) return false;

        site = new ShipwreckSite(cx, cz, ground, inland, SplitMix64.Unit(roll, 3) < 0.5f, roll);
        return true;
    }

    private static float OceanAt(int x, int z) => BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);

    // Every sampled column under the hull on the beach, dry and within MaxStep of the middle's ground
    private static bool LiesLevel(int cx, int cz, int ground, int inland)
    {
        var (ax, az) = ShipwreckSite.StepOf(inland);
        const int halfLength = (int)(ShipwreckConfig.Length * 0.5f) + 2;
        const int halfBeam = (int)ShipwreckConfig.HalfBeam + 1;
        for (var along = -halfLength; along <= halfLength; along += ShipwreckConfig.SampleStep)
        for (var across = -halfBeam; across <= halfBeam; across += ShipwreckConfig.SampleStep)
        {
            var x = cx + ax * along + az * across;
            var z = cz + az * along - ax * across;
            var h = RuinPlacement.HeightAt(x, z);
            if (Math.Abs(h - ground) > ShipwreckConfig.MaxStep || TerrainGenerator.IsWaterColumn(x, z, h)) return false;
        }
        return true;
    }

    private static bool BoxMeets(ShipwreckSite site, int minX, int minZ, int maxX, int maxZ) =>
        site.CenterX + Reach >= minX && site.CenterX - Reach <= maxX
        && site.CenterZ + Reach >= minZ && site.CenterZ - Reach <= maxZ;

    /// <summary>The wreck nearest column (<paramref name="x"/>, <paramref name="z"/>) within <paramref name="rings"/>
    /// rings of wreck cells, or false when none of them holds one.</summary>
    public static bool TryFindNearest(int x, int z, int rings, out ShipwreckSite site, Func<ShipwreckSite, bool>? skip = null)
    {
        site = null!;
        var best = double.MaxValue;
        for (var ring = 0; ring <= rings; ring++)
        {
            // Every wreck farther out than this ring lies at least this far away
            if (best < (double)(ring - 1) * Cell * ((ring - 1) * Cell) && ring > 1) break;
            for (var dx = -ring; dx <= ring; dx++)
            for (var dz = -ring; dz <= ring; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
                if (!TryGetSite(CellOf(x) + dx, CellOf(z) + dz, out var candidate) || skip?.Invoke(candidate) == true) continue;
                var ox = (double)candidate.CenterX - x;
                var oz = (double)candidate.CenterZ - z;
                if (ox * ox + oz * oz >= best) continue;
                best = ox * ox + oz * oz;
                site = candidate;
            }
        }
        return site != null;
    }

    /// <summary>Whether any wreck's footprint box overlaps the box.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        for (var cellX = CellOf(minX); cellX <= CellOf(maxX); cellX++)
        for (var cellZ = CellOf(minZ); cellZ <= CellOf(maxZ); cellZ++)
            if (TryGetSite(cellX, cellZ, out var site) && BoxMeets(site, minX, minZ, maxX, maxZ))
                return true;
        return false;
    }

    /// <summary>The highest <see cref="ShipwreckSite.TopY"/> of the wrecks over the chunk column at (<paramref name="worldX0"/>,
    /// <paramref name="worldZ0"/>), or <see cref="int.MinValue"/>.</summary>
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

    /// <summary>The world-y band <see cref="Stamp"/> can write round a chunk column whose neighborhood has these ground
    /// heights.</summary>
    internal static StampBand Band(int neighborhoodMinHeight, int neighborhoodMaxHeight) =>
        new(neighborhoodMinHeight - ShipwreckConfig.Depth, neighborhoodMaxHeight + ShipwreckConfig.Top);

    /// <summary>Stamps the part of every wreck that reaches the chunk whose minimum corner is (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>).</summary>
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

    private static void StampSite(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0, ShipwreckSite site)
    {
        var plan = site.Blueprint;
        for (var y = Math.Max(worldY0, site.BottomY); y <= Math.Min(worldY0 + Chunk.Size - 1, site.TopY); y++)
        for (var z = Math.Max(worldZ0, site.CenterZ - Reach); z <= Math.Min(worldZ0 + Chunk.Size - 1, site.CenterZ + Reach); z++)
        for (var x = Math.Max(worldX0, site.CenterX - Reach); x <= Math.Min(worldX0 + Chunk.Size - 1, site.CenterX + Reach); x++)
        {
            var (id, cellState) = plan.At(x - site.CenterX, y - site.Ground, z - site.CenterZ);
            if (id == ShipwreckBlueprint.Keep) continue;
            StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0), id, cellState);
        }
    }
}
