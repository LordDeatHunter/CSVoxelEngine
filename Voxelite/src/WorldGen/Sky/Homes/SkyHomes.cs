using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Core;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Sky.Homes;

/// <summary>
/// The homes of the vanished sky people: at most one lone home or bell pavilion in every cell of
/// <see cref="SkyHomeConfig.HomeCellBlocks"/> (<see cref="SkyLoneHomes"/>) and one hamlet in every cell of
/// <see cref="SkyHomeConfig.HamletCellBlocks"/> (<see cref="SkyHamlets"/>), a lone home giving way to a hamlet. A site lies
/// whole inside its cell, so a column asks one cell of each and nothing round it. <see cref="CellAt"/> is the one rule the
/// stamp and any point query share. A pure function of the cell and the seed, cached; Dynamic worlds only. It reads the
/// bare land of the islands, never their flora, trees or clouds, which all ask it what to keep clear of. GL-free.
/// </summary>
public static class SkyHomes
{
    private static readonly GenerationalCache<(int X, int Z), SkyHomeSite?> Homes =
        new(SkyHomeConfig.CacheCapacity, SkyHomeConfig.CacheGenerations);

    private static readonly GenerationalCache<(int X, int Z), SkyHomeSite?> Hamlets =
        new(SkyHomeConfig.CacheCapacity, SkyHomeConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), SkyHomeSite?> BuildHome = static key => SkyLoneHomes.Build(key.X, key.Z);
    private static readonly Func<(int X, int Z), SkyHomeSite?> BuildHamlet = static key => SkyHamlets.Build(key.X, key.Z);

    /// <summary>Whether this world has any.</summary>
    internal static bool Live => SkyHomeConfig.SkyHomesEnabled && SkyIslands.Organic && StructureRegistry.Of(StructureKind.SkyHome).Count > 0;

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache()
    {
        Homes.Clear();
        Hamlets.Clear();
    }

    /// <summary>The lone home or bell pavilion of a home cell, or null.</summary>
    public static SkyHomeSite? HomeOf(int cellX, int cellZ) => Live ? Homes.GetOrAdd((cellX, cellZ), BuildHome) : null;

    /// <summary>The hamlet of a hamlet cell, or null.</summary>
    public static SkyHomeSite? HamletOf(int cellX, int cellZ) => Live ? Hamlets.GetOrAdd((cellX, cellZ), BuildHamlet) : null;

    /// <summary>The cell a site writes at world (x, y, z), or <see cref="StructureCell.None"/>.</summary>
    public static int CellAt(int x, int y, int z)
    {
        var cell = HomeAt(x, z)?.CellAt(x, y, z) ?? StructureCell.None;
        return cell != StructureCell.None ? cell : HamletAt(x, z)?.CellAt(x, y, z) ?? StructureCell.None;
    }

    /// <summary>Whether a site keeps the cell free of trees, plants and vines.</summary>
    internal static bool Covers(int x, int y, int z) =>
        Live && (HomeAt(x, z)?.Covers(x, y, z) == true || HamletAt(x, z)?.Covers(x, y, z) == true);

    /// <summary>Whether any site's box comes into the inclusive world box: what a cloud keeps clear of.</summary>
    internal static bool Meets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        if (!Live) return false;
        for (var cx = CellOf(minX, SkyHomeConfig.HomeCellBlocks); cx <= CellOf(maxX, SkyHomeConfig.HomeCellBlocks); cx++)
        for (var cz = CellOf(minZ, SkyHomeConfig.HomeCellBlocks); cz <= CellOf(maxZ, SkyHomeConfig.HomeCellBlocks); cz++)
            if (HomeOf(cx, cz)?.Meets(minX, minY, minZ, maxX, maxY, maxZ) == true) return true;
        return HamletMeets(minX, minY, minZ, maxX, maxY, maxZ);
    }

    /// <summary>Whether a hamlet stands too near the lone site.</summary>
    internal static bool HamletMeets(SkyHomeSite site)
    {
        const int gap = SkyHomeConfig.Clearance;
        return HamletMeets(site.MinX - gap, site.MinY - gap, site.MinZ - gap, site.MaxX + gap, site.MaxY + gap, site.MaxZ + gap);
    }

    /// <summary>
    /// The site of <paramref name="kind"/> whose arrival is nearest column (<paramref name="x"/>, <paramref name="z"/>), among
    /// the cells within <paramref name="maxRings"/> rings of its own, asked ring by ring until no farther one can hold a
    /// nearer. A site <paramref name="skip"/> reports true for is passed over.
    /// </summary>
    internal static bool TryFindNearest(SkyHomeSiteKind kind, int x, int z, int maxRings, out SkyHomeSite nearest,
        Func<SkyHomeSite, bool>? skip = null)
    {
        nearest = null!;
        if (!Live) return false;
        var blocks = kind == SkyHomeSiteKind.Hamlet ? SkyHomeConfig.HamletCellBlocks : SkyHomeConfig.HomeCellBlocks;
        int homeX = CellOf(x, blocks), homeZ = CellOf(z, blocks);
        var best = double.MaxValue;
        for (var ring = 0; ring <= maxRings; ring++)
        {
            // Every column of this ring lies at least this far off
            var inside = (ring - 1.0) * blocks;
            if (ring > 0 && best <= inside * inside) break;
            for (var cx = homeX - ring; cx <= homeX + ring; cx++)
            for (var cz = homeZ - ring; cz <= homeZ + ring; cz++)
            {
                if (Math.Max(Math.Abs(cx - homeX), Math.Abs(cz - homeZ)) != ring) continue;
                var site = kind == SkyHomeSiteKind.Hamlet ? HamletOf(cx, cz) : HomeOf(cx, cz);
                if (site == null || site.Kind != kind || skip?.Invoke(site) == true) continue;
                double dx = site.X - x, dz = site.Z - z;
                if (dx * dx + dz * dz >= best) continue;
                best = dx * dx + dz * dz;
                nearest = site;
            }
        }

        return best < double.MaxValue;
    }

    /// <summary>
    /// The bell pavilion or gate of the generated world nearest <paramref name="at"/>, within <paramref name="radius"/> of it:
    /// false when there is none. Reads finished sites only (<see cref="GenerationalCache{TKey,TValue}.TryPeek"/>): where the
    /// land is loaded its cell has been built.
    /// </summary>
    internal static bool TryFindShrineNear(Vector3 at, float radius, out PlacedStructure shrine)
    {
        shrine = default;
        if (!Live) return false;
        int x = (int)MathF.Floor(at.X), z = (int)MathF.Floor(at.Z);
        var best = radius * radius;
        if (Homes.TryPeek((CellOf(x, SkyHomeConfig.HomeCellBlocks), CellOf(z, SkyHomeConfig.HomeCellBlocks)), out var home))
            Nearest(home, ref shrine);
        if (Hamlets.TryPeek((CellOf(x, SkyHomeConfig.HamletCellBlocks), CellOf(z, SkyHomeConfig.HamletCellBlocks)), out var hamlet))
            Nearest(hamlet, ref shrine);
        return best < radius * radius;

        void Nearest(SkyHomeSite? site, ref PlacedStructure found)
        {
            foreach (var b in site?.Buildings ?? [])
            {
                if (b.Template != SkyHomeTemplates.Pavilion && b.Template != SkyHomeTemplates.Gate) continue;
                var far = Vector3.DistanceSquared(at, new Vector3(b.X + 0.5f, b.GroundY, b.Z + 0.5f));
                if (far >= best) continue;
                best = far;
                found = b;
            }
        }
    }

    /// <summary>Whether any site of the generated world comes within <paramref name="radius"/> of <paramref name="at"/> on
    /// every axis. Reads finished sites only, like <see cref="TryFindShrineNear"/>.</summary>
    internal static bool IsNear(Vector3 at, float radius)
    {
        if (!Live) return false;
        var (minX, minY, minZ) = (at - new Vector3(radius)).BlockCell();
        var (maxX, maxY, maxZ) = (at + new Vector3(radius)).BlockCell();
        return Any(Homes, SkyHomeConfig.HomeCellBlocks) || Any(Hamlets, SkyHomeConfig.HamletCellBlocks);

        bool Any(GenerationalCache<(int X, int Z), SkyHomeSite?> sites, int blocks)
        {
            for (var cx = CellOf(minX, blocks); cx <= CellOf(maxX, blocks); cx++)
            for (var cz = CellOf(minZ, blocks); cz <= CellOf(maxZ, blocks); cz++)
                if (sites.TryPeek((cx, cz), out var site) && site?.Meets(minX, minY, minZ, maxX, maxY, maxZ) == true)
                    return true;
            return false;
        }
    }

    /// <summary>Every world y a site can write: the sky's band.</summary>
    internal static StampBand WriteBand() => SkyIslandGenerator.WriteBand();

    /// <summary>Stamps every site reaching the chunk whose minimum corner is (worldX0, worldY0, worldZ0).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (!Live) return;
        const int last = Chunk.Size - 1;
        for (var cx = CellOf(worldX0, SkyHomeConfig.HomeCellBlocks); cx <= CellOf(worldX0 + last, SkyHomeConfig.HomeCellBlocks); cx++)
        for (var cz = CellOf(worldZ0, SkyHomeConfig.HomeCellBlocks); cz <= CellOf(worldZ0 + last, SkyHomeConfig.HomeCellBlocks); cz++)
            Stamp(blocks, ref state, worldX0, worldY0, worldZ0, HomeOf(cx, cz));
        for (var cx = CellOf(worldX0, SkyHomeConfig.HamletCellBlocks); cx <= CellOf(worldX0 + last, SkyHomeConfig.HamletCellBlocks); cx++)
        for (var cz = CellOf(worldZ0, SkyHomeConfig.HamletCellBlocks); cz <= CellOf(worldZ0 + last, SkyHomeConfig.HamletCellBlocks); cz++)
            Stamp(blocks, ref state, worldX0, worldY0, worldZ0, HamletOf(cx, cz));
    }

    private static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0, SkyHomeSite? site)
    {
        const int last = Chunk.Size - 1;
        if (site == null || !site.Meets(worldX0, worldY0, worldZ0, worldX0 + last, worldY0 + last, worldZ0 + last)) return;
        for (var x = Math.Max(site.MinX, worldX0); x <= Math.Min(site.MaxX, worldX0 + last); x++)
        for (var z = Math.Max(site.MinZ, worldZ0); z <= Math.Min(site.MaxZ, worldZ0 + last); z++)
        for (var y = Math.Max(site.MinY, worldY0); y <= Math.Min(site.MaxY, worldY0 + last); y++)
        {
            var cell = site.CellAt(x, y, z);
            if (cell != StructureCell.None)
                StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0), cell);
        }
    }

    private static bool HamletMeets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        for (var cx = CellOf(minX, SkyHomeConfig.HamletCellBlocks); cx <= CellOf(maxX, SkyHomeConfig.HamletCellBlocks); cx++)
        for (var cz = CellOf(minZ, SkyHomeConfig.HamletCellBlocks); cz <= CellOf(maxZ, SkyHomeConfig.HamletCellBlocks); cz++)
            if (HamletOf(cx, cz)?.Meets(minX, minY, minZ, maxX, maxY, maxZ) == true) return true;
        return false;
    }

    private static SkyHomeSite? HomeAt(int x, int z) =>
        HomeOf(CellOf(x, SkyHomeConfig.HomeCellBlocks), CellOf(z, SkyHomeConfig.HomeCellBlocks));

    private static SkyHomeSite? HamletAt(int x, int z) =>
        HamletOf(CellOf(x, SkyHomeConfig.HamletCellBlocks), CellOf(z, SkyHomeConfig.HamletCellBlocks));

    private static int CellOf(int world, int blocks) => MathUtils.FloorDiv(world, blocks);
}
