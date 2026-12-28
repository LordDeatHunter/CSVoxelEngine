using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.UnderJungle;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// Where the jungle shrines stand: at most one to a square of <see cref="JungleShrineConfig.CellHalls"/> halls of the
/// underground jungle, in Dynamic worlds only, a pure function of (cell, seed) judged once and cached. A shrine lies wholly
/// inside its cell, so whatever asks about a place only looks at the cells the place itself lies in. The verdict reads the
/// land heights, the underground jungle and nothing of any other structure; every one of those keeps off a shrine instead
/// (<see cref="FeatureExclusion"/> at the surface, <see cref="Meets"/> below it), so the order is one way.
/// </summary>
public static class JungleShrinePlacement
{
    // The next structure salt after the shipwrecks' 0x5E8B
    private const int Salt = 0x5E8C;
    private const int Cell = JungleShrineConfig.CellBlocks;

    private static readonly GenerationalCache<(int X, int Z), JungleShrineSite?> Cache =
        new(JungleShrineConfig.SiteCacheCapacity, JungleShrineConfig.SiteCacheGenerations);

    private static readonly Func<(int X, int Z), JungleShrineSite?> BuildFor = static key =>
        ShrinePlanner.Build(key.X, key.Z, SplitMix64.Hash(key.X, key.Z, WorldGenerationConfig.Seed ^ Salt));

    /// <summary>Drops every cached shrine (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>Whether this world has shrines.</summary>
    internal static bool Active => JungleShrineConfig.Enabled && UnderJungleLand.Active;

    internal static int CellOf(int world) => MathUtils.FloorToInt(world / (float)Cell);

    /// <summary>The shrine of a placement cell, or false when it holds none.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out JungleShrineSite site)
    {
        site = null!;
        if (!Active || Cache.GetOrAdd((cellX, cellZ), BuildFor) is not { } built) return false;
        site = built;
        return true;
    }

    /// <summary>The shrine one of whose parts holds the cell (x, y, z), or false.</summary>
    public static bool TryFindHolding(int x, int y, int z, out JungleShrineSite site) =>
        TryGetSite(CellOf(x), CellOf(z), out site) && site.Holds(x, y, z);

    /// <summary>Whether a shrine on the surface, or the ground eased round it, reaches into the columns.</summary>
    internal static bool MeetsSurface(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        for (var cellX = CellOf(minX); cellX <= CellOf(maxX); cellX++)
        for (var cellZ = CellOf(minZ); cellZ <= CellOf(maxZ); cellZ++)
            if (TryGetSite(cellX, cellZ, out var site) && site.MeetsSurface(minX, minZ, maxX, maxZ)) return true;
        return false;
    }

    /// <summary>Whether any part of a shrine, its way down included, meets the box: what digs or builds under the ground
    /// asks this.</summary>
    internal static bool Meets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        if (!Active) return false;
        var box = new ShrineBox(minX, minY, minZ, maxX, maxY, maxZ);
        for (var cellX = CellOf(minX); cellX <= CellOf(maxX); cellX++)
        for (var cellZ = CellOf(minZ); cellZ <= CellOf(maxZ); cellZ++)
            if (TryGetSite(cellX, cellZ, out var site) && site.Meets(box)) return true;
        return false;
    }

    /// <summary>Whether a lower shrine or the ground before it reaches into the columns: what grows in the underground
    /// jungle keeps off it.</summary>
    internal static bool MeetsGate(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        for (var cellX = CellOf(minX); cellX <= CellOf(maxX); cellX++)
        for (var cellZ = CellOf(minZ); cellZ <= CellOf(maxZ); cellZ++)
            if (TryGetSite(cellX, cellZ, out var site) && site.MeetsGate(minX, minZ, maxX, maxZ)) return true;
        return false;
    }

    /// <summary>Eases the ground at a column to the shrine standing on it, for the heightmap build; whether one does.</summary>
    internal static bool Shape(int x, int z, ref int height) =>
        TryGetSite(CellOf(x), CellOf(z), out var site) && ShrineTemple.Shape(site, x, z, ref height);

    /// <summary>The highest cell a surface shrine writes over the chunk column at (<paramref name="worldX0"/>,
    /// <paramref name="worldZ0"/>), or <see cref="int.MinValue"/>.</summary>
    internal static int TopReaching(int worldX0, int worldZ0) =>
        TryGetSite(CellOf(worldX0), CellOf(worldZ0), out var site)
        && site.MeetsSurface(worldX0, worldZ0, worldX0 + Chunk.SizeMask, worldZ0 + Chunk.SizeMask) ? site.TopY : int.MinValue;

    /// <summary>Copies the part of the chunk's shrine that lies in it. A cell's side is a whole number of chunks, so a chunk
    /// never lies in two.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (TryGetSite(CellOf(worldX0), CellOf(worldZ0), out var site)) site.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
    }

    /// <summary>Every shrine whose upper or lower shrine stands within <paramref name="radius"/> of the column.</summary>
    public static IEnumerable<JungleShrineSite> SitesNear(int x, int z, int radius)
    {
        for (var cellX = CellOf(x - radius); cellX <= CellOf(x + radius); cellX++)
        for (var cellZ = CellOf(z - radius); cellZ <= CellOf(z + radius); cellZ++)
        {
            if (!TryGetSite(cellX, cellZ, out var site)) continue;
            if (Math.Min(Squared(site.Front, x, z), Squared(site.Exit, x, z)) <= (double)radius * radius) yield return site;
        }
    }

    /// <summary>The shrine whose front is nearest the column among the cells within <paramref name="maxRings"/> of its own,
    /// passing over any <paramref name="skip"/> refuses: <c>/locate jungle_shrine</c>.</summary>
    public static bool TryFindNearest(int x, int z, int maxRings, out JungleShrineSite site, Func<JungleShrineSite, bool>? skip = null)
    {
        site = null!;
        int homeX = CellOf(x), homeZ = CellOf(z);
        var best = double.MaxValue;
        for (var ring = 0; ring <= maxRings; ring++)
        {
            // Nothing in this ring or past it can be nearer than what was found
            if (best < (double)(ring - 1) * Cell * ((ring - 1) * Cell) && ring > 0) break;
            for (var cellX = homeX - ring; cellX <= homeX + ring; cellX++)
            for (var cellZ = homeZ - ring; cellZ <= homeZ + ring; cellZ++)
            {
                if (Math.Max(Math.Abs(cellX - homeX), Math.Abs(cellZ - homeZ)) != ring) continue;
                if (!TryGetSite(cellX, cellZ, out var candidate) || skip?.Invoke(candidate) == true) continue;
                var distance = Squared(candidate.Front, x, z);
                if (distance >= best) continue;
                best = distance;
                site = candidate;
            }
        }
        return best < double.MaxValue;
    }

    private static double Squared((int X, int Y, int Z) at, int x, int z)
    {
        double dx = at.X - x, dz = at.Z - z;
        return dx * dx + dz * dz;
    }
}
