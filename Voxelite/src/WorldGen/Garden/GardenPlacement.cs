using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.WorldGen.Garden;

/// <summary>
/// Where the Lost Gardens stand (Dynamic worlds): at most one on a great sky landmass (<see cref="SkyLandmasses"/>), of
/// the first band or a high one. A landmass's cell rolls for one, then hashed spots on it are judged and the first good
/// one wins: meadow all round, well in from the coast, on a plate whose height leaves room for the giant tree over the
/// hill and the boss's hall under it. The garden brings its own plate and hill (<see cref="GardenShape"/>), so it never
/// needs a plate that is big enough. A site is judged by the landmass's natural land only; everything else in the sky
/// (islands, sky trees, ruins, waystones, citadels, clouds) keeps off it by asking here, one way. A pure function of
/// (cell, seed), cached; a cell that rolls none costs one hash.
/// </summary>
public static class GardenPlacement
{
    private const int Salt = 0x5E89;
    private const int SetSalt = 0x10000;
    private const int Sets = SkyStoreys.HighLandmasses + 1;
    private const int Cell = SkyIslandConfig.LandmassCellBlocks;

    // The farthest a garden's columns lie from its landmass's cell, whose rolled center is inside it
    private const int MaxReach = (int)SkyIslandConfig.LandmassMaxRadius + 1;

    // The ring the biome is sampled on round a spot, and how far past the mouth the way in is judged
    private const float MeadowRing = 50f;
    private const int RingSamples = 8;
    private const int ApproachProbe = (int)(GardenConfig.RimMinBlocks + GardenConfig.RimWobbleBlocks) + 6;
    // The columns round the mouth and its path no sky tree roots in, so no crown hangs over either
    private const int TreeClearU = GardenMouth.FaceU + 18;
    private const int TreeClearV = 20;

    private static readonly GenerationalCache<(int X, int Z, int Set), GardenSite?> Cache =
        new(GardenConfig.SiteCacheCapacity, GardenConfig.SiteCacheGenerations);

    private static readonly Func<(int X, int Z, int Set), GardenSite?> BuildFor = static key => Build(key.X, key.Z, key.Set);

    // Per thread and landmass set: the garden of the landmass asked last, since the column code asks for one landmass
    // column after column
    [ThreadStatic] private static Memo[]? t_memo;

    private struct Memo
    {
        internal int Generation;
        internal float CenterX, CenterZ;
        internal GardenSite? Site;
    }

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    // The landmass cell a world coordinate lies in
    private static int CellOf(int v) => (int)Math.Floor((double)v / Cell);

    /// <summary>The landmass cell's roll, before any land is asked for.</summary>
    internal static bool Rolls(int cellX, int cellZ, int set, out ulong hash)
    {
        hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ (Salt + SetSalt * set));
        return GardenConfig.GardensEnabled && WorldSeed.Profile == WorldGenProfile.Dynamic
               && SplitMix64.Unit(hash, 0) < GardenConfig.Chance;
    }

    /// <summary>The garden on the landmass of cell (<paramref name="cellX"/>, <paramref name="cellZ"/>) of
    /// <paramref name="set"/>, or false when there is none.</summary>
    public static bool TryGetSite(int cellX, int cellZ, int set, out GardenSite site)
    {
        site = null!;
        if (!Rolls(cellX, cellZ, set, out _)) return false;
        var built = Cache.GetOrAdd((cellX, cellZ, set), BuildFor);
        if (built == null) return false;
        site = built;
        return true;
    }

    /// <summary>The garden on <paramref name="landmass"/>, or false: what the landmass's column code asks per column.</summary>
    internal static bool TryOnLandmass(in SkyIsland landmass, out GardenSite site)
    {
        var set = SkyLandmasses.SetOf(landmass);
        var memos = t_memo ??= new Memo[Sets];
        ref var memo = ref memos[set];
        var generation = SkyIslands.Generation;
        if (memo.Generation != generation || memo.CenterX != landmass.CenterX || memo.CenterZ != landmass.CenterZ)
        {
            var cellX = CellOf((int)MathF.Floor(landmass.CenterX));
            var cellZ = CellOf((int)MathF.Floor(landmass.CenterZ));
            // Only for the world's own landmass there, never one a test made up
            var own = TryGetSite(cellX, cellZ, set, out var found)
                      && SkyLandmasses.TryGetLandmass(cellX, cellZ, out var there, set) && there == landmass;
            // Building the site asked nothing of this memo, so the slot is still ours
            memo = new Memo
            {
                Generation = generation, CenterX = landmass.CenterX, CenterZ = landmass.CenterZ, Site = own ? found : null,
            };
        }
        site = memo.Site!;
        return memo.Site != null;
    }

    private static GardenSite? Build(int cellX, int cellZ, int set)
    {
        if (!Rolls(cellX, cellZ, set, out var hash) || !SkyLandmasses.TryGetLandmass(cellX, cellZ, out var landmass, set))
            return null;
        // The whole plate inside the landmass's bounding disc: every reader looks for a landmass's land only there
        var room = (landmass.Radius - GardenShape.Reach - 2) * GardenConfig.SpotSpread;
        for (var attempt = 0; attempt < GardenConfig.SpotTries; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)(attempt + 1));
            var angle = SplitMix64.Unit(roll, 0) * MathF.Tau;
            var distance = MathF.Sqrt(SplitMix64.Unit(roll, 1)) * room;
            var x = (int)MathF.Floor(landmass.CenterX + MathF.Cos(angle) * distance);
            var z = (int)MathF.Floor(landmass.CenterZ + MathF.Sin(angle) * distance);
            if (!TryGround(landmass, set, x, z, out var baseY)) continue;
            return new GardenSite(cellX, cellZ, set, x, z, baseY, FacingAt(landmass, x, z, baseY, roll), roll);
        }
        return null;
    }

    // The ground row of a garden at the spot: its natural plate's base, moved no more than a little so that the whole
    // garden fits between the band's bottom and its top
    private static bool TryGround(in SkyIsland landmass, int set, int x, int z, out int baseY)
    {
        baseY = 0;
        if (!SkyLandmasses.TryGetCoastEdge(landmass, x, z, out _, out var edge) || edge < GardenConfig.CoastClearBlocks) return false;
        var plate = SkyPlates.At(landmass, x, z);
        if (plate.Missing) return false;
        baseY = Math.Clamp(plate.BaseY, SkyStoreys.LandmassBottom(set) + GardenShape.MaxDown,
            SkyStoreys.LandmassTop(set) - GardenShape.MaxUp);
        if (Math.Abs(baseY - plate.BaseY) > GardenConfig.MaxBaseShift) return false;

        if (SkyBiomeField.At(x, z) != SkyBiome.Meadow) return false;
        for (var i = 0; i < RingSamples; i++)
        {
            var angle = MathF.Tau * i / RingSamples;
            if (SkyBiomeField.At(x + MathF.Cos(angle) * MeadowRing, z + MathF.Sin(angle) * MeadowRing) != SkyBiome.Meadow) return false;
        }
        return true;
    }

    // The way the mouth faces: the first side, from a hashed one round, whose path leads on over land the garden is merged
    // with; the hashed one when every side ends at a rift
    private static int FacingAt(in SkyIsland landmass, int x, int z, int baseY, ulong hash)
    {
        var first = (int)(SplitMix64.Mix(hash + 5) & 3);
        for (var i = 0; i < 4; i++)
        {
            var facing = first + i & 3;
            var (outX, outZ) = facing switch { 0 => (0, -1), 1 => (1, 0), 2 => (0, 1), _ => (-1, 0) };
            int px = x + outX * ApproachProbe, pz = z + outZ * ApproachProbe;
            if (SkyLandmasses.TryGetNaturalColumn(landmass, px, pz, out var plateBaseY, out _, out _)
                && Math.Abs(plateBaseY - baseY) <= GardenConfig.MergeBaseRows)
                return facing;
        }
        return first;
    }

    /// <summary>Whether a square <paramref name="half"/> columns round (<paramref name="x"/>, <paramref name="z"/>) meets the
    /// garden of <paramref name="landmass"/>: where no ruin and no waystone of the landmass may stand.</summary>
    internal static bool Covers(in SkyIsland landmass, int x, int z, int half) =>
        TryOnLandmass(landmass, out var site) && x + half >= site.MinX && x - half <= site.MaxX && z + half >= site.MinZ
        && z - half <= site.MaxZ;

    /// <summary>The chance of a sky tree rooted in the column of <paramref name="landmass"/>, given its biome's own
    /// <paramref name="chance"/>: a forest on a garden's hill, none round its mouth and on its bare rock.</summary>
    internal static float TreeChanceAt(in SkyIsland landmass, int x, int z, float chance)
    {
        if (!TryOnLandmass(landmass, out var site)) return chance;
        var dx = x - site.CenterX;
        var dz = z - site.CenterZ;
        if (dx * dx + dz * dz >= GardenShape.Reach * GardenShape.Reach) return chance;
        var (u, v) = site.ToLocal(x, z);
        if ((u < TreeClearU && Math.Abs(v) < TreeClearV) || GardenShape.OnOutcrop(site, u, v)) return 0f;
        return GardenConfig.ForestTreeChance;
    }

    /// <summary>Whether any garden's box meets the inclusive world box: what a citadel's bridge and a cloud keep clear
    /// of.</summary>
    internal static bool Meets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        foreach (var site in SitesMeeting(minX, minZ, maxX, maxZ))
            if (site.BottomY <= maxY && site.TopY >= minY) return true;
        return false;
    }

    /// <summary>The garden whose own volume (<see cref="GardenSite.Holds"/>) holds the cell, or false.</summary>
    public static bool TryFindHolding(int x, int y, int z, out GardenSite site)
    {
        site = null!;
        // Off the sky no garden is even asked for
        if (y < WorldGenerationConfig.SkyIslandBottomY || y > WorldGenerationConfig.SkyIslandTopY) return false;
        foreach (var near in SitesMeeting(x, z, x, z))
        {
            if (!near.Holds(x, y, z)) continue;
            site = near;
            return true;
        }
        return false;
    }

    /// <summary>Whether a point lies inside a garden's dungeon (<see cref="GardenSite.IsIndoors"/>): its rooms, halls and
    /// the walls round them, not the hill over them.</summary>
    public static bool IsIndoors(Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        return TryFindHolding(x, y, z, out var site) && site.IsIndoors(x, y, z);
    }

    // Every garden whose columns meet the box
    private static IEnumerable<GardenSite> SitesMeeting(int minX, int minZ, int maxX, int maxZ)
    {
        for (var cellX = CellOf(minX - MaxReach); cellX <= CellOf(maxX + MaxReach); cellX++)
        for (var cellZ = CellOf(minZ - MaxReach); cellZ <= CellOf(maxZ + MaxReach); cellZ++)
        for (var set = 0; set < Sets; set++)
        {
            if (!TryGetSite(cellX, cellZ, set, out var site)) continue;
            if (site.MaxX >= minX && site.MinX <= maxX && site.MaxZ >= minZ && site.MinZ <= maxZ) yield return site;
        }
    }

    /// <summary>Stamps every garden reaching the chunk whose minimum corner is (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        foreach (var site in SitesInChunk(worldX0, worldY0, worldZ0))
            GardenCells.StampSite(blocks, ref state, worldX0, worldY0, worldZ0, site);
    }

    /// <summary>Every garden that may write in the chunk whose minimum corner is (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>).</summary>
    internal static IEnumerable<GardenSite> SitesInChunk(int worldX0, int worldY0, int worldZ0)
    {
        foreach (var site in SitesMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1))
            if (site.TopY >= worldY0 && site.BottomY <= worldY0 + Chunk.Size - 1) yield return site;
    }

    /// <summary>Every garden whose middle lies within <paramref name="radius"/> of (<paramref name="x"/>,
    /// <paramref name="z"/>), whatever its height: the map's marks and the simulation's site lookups.</summary>
    public static IEnumerable<GardenSite> SitesNear(int x, int z, int radius)
    {
        foreach (var site in SitesMeeting(x - radius, z - radius, x + radius, z + radius))
            if (DistanceSquared(site, x, z) <= (double)radius * radius) yield return site;
    }

    private static double DistanceSquared(GardenSite site, int x, int z)
    {
        var dx = (double)site.CenterX - x;
        var dz = (double)site.CenterZ - z;
        return dx * dx + dz * dz;
    }

    /// <summary>
    /// The garden nearest column (<paramref name="x"/>, <paramref name="z"/>) among the landmass cells within
    /// <paramref name="maxRings"/> Chebyshev rings of that column's own, skipping any <paramref name="skip"/> reports, or
    /// false when none is left (always false outside the Dynamic profile): <c>/locate lost_garden</c> and the garden map.
    /// The rings are walked outward and stop once no farther cell can hold a nearer one, so a search judges only the
    /// landmasses round it. Pure and thread-safe.
    /// </summary>
    public static bool TryFindNearest(int x, int z, int maxRings, out GardenSite site, Func<GardenSite, bool>? skip = null)
    {
        site = null!;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        var homeX = CellOf(x);
        var homeZ = CellOf(z);
        var best = double.MaxValue;
        for (var ring = 0; ring <= maxRings; ring++)
        {
            // A garden of ring r stands at least r - 1 cells away, less how far it may lie from its landmass's center
            var nearest = (ring - 1.0) * Cell - MaxReach;
            if (nearest > 0 && nearest * nearest > best) break;
            for (var cellX = homeX - ring; cellX <= homeX + ring; cellX++)
            for (var cellZ = homeZ - ring; cellZ <= homeZ + ring; cellZ++)
            {
                if (Math.Max(Math.Abs(cellX - homeX), Math.Abs(cellZ - homeZ)) != ring) continue;
                for (var set = 0; set < Sets; set++)
                {
                    if (!TryGetSite(cellX, cellZ, set, out var candidate) || skip?.Invoke(candidate) == true) continue;
                    var distance = DistanceSquared(candidate, x, z);
                    if (distance >= best) continue;
                    best = distance;
                    site = candidate;
                }
            }
        }
        return best < double.MaxValue;
    }
}
