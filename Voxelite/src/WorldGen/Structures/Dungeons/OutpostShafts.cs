using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Outposts;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// Shafts that link the surface to the abandoned outposts (Dynamic worlds only): a dungeon kind whose shaft access names a
/// <see cref="ShaftAccess.LinkOutposts"/> chance (the collapsed mineshaft) lends its shaft to that share of the outposts.
/// The shaft drops into the hall halfway out from its center, in the first of a few hashed directions clear of its huts and
/// timber props, through the rock over the hall's
/// ceiling there, from its entrance stood on the ground like a surface ruin (<see cref="RuinPlacement.TrySurfaceGround"/>);
/// the rope hangs to the hall's floor, and an outpost deeper than <see cref="WorldFeatureConfig.DungeonOutpostShaftMaxDepth"/>
/// under that ground gets none. The cells are the dungeon shaft's own (<see cref="DungeonGenerator.ShaftCell"/>), less the
/// lining wherever the hall is open. A pure function of the outpost cell and the seed, cached; stamped in the dungeons'
/// stage, after the outposts.
/// </summary>
public static class OutpostShafts
{
    // Salt of the roll an outpost makes for its shaft
    private const int Salt = 0x5E83;

    private static readonly GenerationalCache<(int X, int Z), (ShaftOpening Opening, int CeilingY, OutpostSite Site)?> Cache =
        new(WorldFeatureConfig.DungeonCacheCapacity, WorldFeatureConfig.DungeonCacheGenerations);

    private static readonly Func<(int X, int Z), (ShaftOpening, int, OutpostSite)?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Drops every cached link (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The shaft the outpost of cell (cellX, cellZ) got, with the hall's ceiling row over it, or null.</summary>
    public static (ShaftOpening Opening, int CeilingY, OutpostSite Site)? Of(int cellX, int cellZ) =>
        WorldSeed.Profile == WorldGenProfile.Dynamic && OutpostConfig.Enabled ? Cache.GetOrAdd((cellX, cellZ), BuildFor) : null;

    /// <summary>Whether a linked shaft's entrance stands in the box [minX, maxX] x [minZ, maxZ].</summary>
    internal static bool EntranceMeets(int minX, int minZ, int maxX, int maxZ)
    {
        if (Lender() == null) return false;
        const int reach = OutpostConfig.Reach;
        const int shift = OutpostConfig.CellShift;
        for (var cellX = (minX - reach) >> shift; cellX <= (maxX + reach) >> shift; cellX++)
        for (var cellZ = (minZ - reach) >> shift; cellZ <= (maxZ + reach) >> shift; cellZ++)
        {
            if (Of(cellX, cellZ) is not { Opening: var shaft }) continue;
            var half = shaft.Access.Entrance.Half;
            if (shaft.X + half >= minX && shaft.X - half <= maxX && shaft.Z + half >= minZ && shaft.Z - half <= maxZ)
                return true;
        }
        return false;
    }

    /// <summary>Stamps every linked shaft reaching the chunk whose minimum corner is (worldX0, worldY0, worldZ0).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (Lender() == null) return;
        foreach (var (cellX, cellZ) in OutpostSites.CellsReaching(worldX0, worldZ0))
        {
            if (Of(cellX, cellZ) is not { } link) continue;
            var (opening, ceilingY, site) = link;
            var half = opening.Access.Entrance.Half;
            var xHi = Math.Min(opening.X + half, worldX0 + Chunk.Size - 1);
            var zHi = Math.Min(opening.Z + half, worldZ0 + Chunk.Size - 1);
            var yHi = Math.Min(opening.TopY, worldY0 + Chunk.Size - 1);
            for (var x = Math.Max(opening.X - half, worldX0); x <= xHi; x++)
            for (var z = Math.Max(opening.Z - half, worldZ0); z <= zHi; z++)
            for (var y = Math.Max(opening.RopeBottomY, worldY0); y <= yHi; y++)
            {
                var cell = DungeonGenerator.ShaftCell(opening, x, y, z, ceilingY);
                if (cell < 0) continue;
                // The lining walls the shaft through rock, never across the hall's open air
                if (StructureCell.BlockOf(cell) == opening.Access.Wall && site.Holds(x, y, z)) continue;
                StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0), cell);
            }
        }
    }

    private static (int X, int Z)? FreeColumn(OutpostSite site, ulong hash)
    {
        const int tries = 8;
        for (var i = 0; i < tries; i++)
        {
            var angle = (SplitMix64.Unit(hash, 1) + i / (float)tries) * MathF.Tau;
            var x = site.CenterX + (int)MathF.Round(MathF.Cos(angle) * site.RadiusX * 0.5f);
            var z = site.CenterZ + (int)MathF.Round(MathF.Sin(angle) * site.RadiusZ * 0.5f);
            if (Clear(site, x, z)) return (x, z);
        }
        return null;
    }

    // No hut footprint or timber prop within a column of (x, z)
    private static bool Clear(OutpostSite site, int x, int z)
    {
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            if (OutpostStamp.IsPropColumn(site, x + dx, z + dz)) return false;
        foreach (var hut in site.Huts)
        {
            var size = hut.Template.Size;
            if (x >= hut.OriginX - 1 && x <= hut.OriginX + size && z >= hut.OriginZ - 1 && z <= hut.OriginZ + size) return false;
        }
        return true;
    }

    // The first dungeon kind whose shaft links outposts
    private static (ShaftAccess Access, float Chance)? Lender()
    {
        foreach (var spec in DungeonRegistry.All)
            if (spec.Access is ShaftAccess { LinkOutposts: > 0f } access)
                return (access, access.LinkOutposts);
        return null;
    }

    private static (ShaftOpening, int, OutpostSite)? Build(int cellX, int cellZ)
    {
        if (Lender() is not { } lender) return null;
        var (access, chance) = lender;
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= chance || !OutpostSites.TryGetSite(cellX, cellZ, out var site)) return null;

        // Halfway from the hall's center to its rim, in the first of a few hashed directions whose column (with the rope's
        // ring) misses the huts and the timber props, so the rope hangs free to the floor
        if (FreeColumn(site, hash) is not { } column) return null;
        var (x, z) = column;
        var top = site.FloorY;
        while (top < site.CenterY + site.RadiusUp + 2 && site.Holds(x, top + 1, z)) top++;
        if (!site.Holds(x, site.FloorY + 1, z)) return null;

        if (!RuinPlacement.TrySurfaceGround(access.Entrance, x, z, out var ground)) return null;
        if (ground - top > WorldFeatureConfig.DungeonOutpostShaftMaxDepth || ground <= top + 2) return null;
        return (new ShaftOpening(access, x, z, ground, (int)(SplitMix64.Mix(hash + 2) & 3), site.FloorY + 1), top, site);
    }
}
