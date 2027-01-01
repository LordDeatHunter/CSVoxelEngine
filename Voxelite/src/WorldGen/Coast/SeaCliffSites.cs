using System;

namespace VoxelEngine.WorldGen.Coast;

/// <summary>
/// The hashed sites along a cliff coast (<see cref="SeaCliffSite"/>): at most one per
/// <see cref="SeaCliffConfig.SiteCellBlocks"/> cell, whose rolled point is projected onto the coast line (where the
/// island-folded ocean weight crosses <see cref="SeaCliffs.Shore"/>) by Newton steps on the continent noise; the cell
/// keeps the site only when the line crosses it well inside, the cliff coast is strong there and high enough for the
/// roofs, and there is sea in front and land behind for the kind it rolled. A verdict reads only the continent, the
/// island fold and the cliff noises, never a land height or the headland fold, so the height and ocean-weight hooks
/// that ask for sites never recurse; it is cached per cell in a <see cref="GenerationalCache{TKey,TValue}"/>.
/// </summary>
internal static class SeaCliffSites
{
    // Salts the cell hash ("SCLF") apart from every other SplitMix64 user
    internal const int Salt = 0x5C1F;

    private static readonly GenerationalCache<(int X, int Z), SeaCliffSite> Cache =
        new(SeaCliffConfig.SiteCacheCapacity, SeaCliffConfig.SiteCacheGenerations);

    private static readonly Func<(int X, int Z), SeaCliffSite> BuildFor = Build;

    /// <summary>The farthest any site reaches from its point.</summary>
    internal static readonly float MaxReach = MathF.Max(
        MathF.Max(SeaCliffConfig.HeadlandMaxLength + SeaCliffConfig.HeadlandMaxHalfWidth,
            SeaCliffConfig.CaveMaxLength + SeaCliffConfig.CaveChamberMaxRadius + SeaCliffConfig.CaveBend),
        MathF.Max(MathF.Max(SeaCliffConfig.CarveInMaxHalfWidth, SeaCliffConfig.CarveInMaxDepth) + SeaCliffConfig.CarveInShelfReach,
            SeaCliffConfig.ThroughMaxLength + 2f * SeaCliffConfig.ClearingMaxRadius + SeaCliffConfig.ClearingWall)) + 3f;

    // How far past a headland's outline its fold still lowers a weight of 1
    private const float FoldReach = (1f - SeaCliffs.Shore) / SeaCliffConfig.HeadlandFoldSlope + 1f;

    // The least weight a headland folds down to
    private const float HeadlandFloor = 0.01f;

    // The continent value whose ocean weight is the shore weight: SmoothStep(t) = 1 - Shore, solved once
    private static readonly float CoastLine = SolveCoastLine();

    /// <summary>Clears the verdicts (<see cref="WorldSeed.Apply"/>, through <see cref="SeaCliffs.Reseed"/>).</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The site of cell (<paramref name="gx"/>, <paramref name="gz"/>), or one that does not
    /// <see cref="SeaCliffSite.Exists"/>.</summary>
    internal static SeaCliffSite SiteAt(int gx, int gz) => Cache.GetOrAdd((gx, gz), BuildFor);

    /// <summary>
    /// Writes the sites whose reach meets the box into <paramref name="sites"/> and returns how many (the buffer holds
    /// every site of the cells in range, at most nine for a box no wider than a cell).
    /// </summary>
    internal static int InBox(float minX, float minZ, float maxX, float maxZ, Span<SeaCliffSite> sites)
    {
        if (SeaCliffConfig.Enabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic) return 0;
        var cell = SeaCliffConfig.SiteCellBlocks;
        TerrainSites.CellRange(minX, cell, MaxReach, out var gx0, out _);
        TerrainSites.CellRange(maxX, cell, MaxReach, out _, out var gx1);
        TerrainSites.CellRange(minZ, cell, MaxReach, out var gz0, out _);
        TerrainSites.CellRange(maxZ, cell, MaxReach, out _, out var gz1);
        var count = 0;
        for (var gx = gx0; gx <= gx1; gx++)
        for (var gz = gz0; gz <= gz1; gz++)
        {
            var site = SiteAt(gx, gz);
            if (!site.Exists) continue;
            if (site.X + site.Reach < minX || site.X - site.Reach > maxX
                || site.Z + site.Reach < minZ || site.Z - site.Reach > maxZ) continue;
            if (count == sites.Length) return count;
            sites[count++] = site;
        }
        return count;
    }

    /// <summary>Whether any site's reach meets the box: a surface structure keeps off the cliff's hollows.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        Span<SeaCliffSite> sites = stackalloc SeaCliffSite[16];
        return InBox(minX, minZ, maxX, maxZ, sites) > 0;
    }

    /// <summary>The headlands' fold of an ocean weight at or past the shore (<see cref="SeaCliffs.WithHeadlands"/>).</summary>
    internal static float FoldHeadlands(float x, float z, float oceanWeight)
    {
        var cell = SeaCliffConfig.SiteCellBlocks;
        var reach = SeaCliffConfig.HeadlandMaxLength + SeaCliffConfig.HeadlandMaxHalfWidth + FoldReach;
        TerrainSites.CellRange(x, cell, reach, out var gx0, out var gx1);
        TerrainSites.CellRange(z, cell, reach, out var gz0, out var gz1);
        for (var gx = gx0; gx <= gx1; gx++)
        for (var gz = gz0; gz <= gz1; gz++)
        {
            var site = SiteAt(gx, gz);
            if (site.Kind != SeaCliffSiteKind.Arch) continue;
            var f = HeadlandDistance(site, x, z);
            if (f >= FoldReach) continue;
            oceanWeight = MathF.Min(oceanWeight, SeaCliffs.Shore + f * SeaCliffConfig.HeadlandFoldSlope);
        }
        // Floored a little over 0: a finger's spine stays coastal land, which the cliff's region and plateau read
        return MathF.Max(oceanWeight, HeadlandFloor);
    }

    /// <summary>
    /// The signed distance from (x, z) to an arch site's headland outline, negative inside: a finger running seaward
    /// from the site's point, tapering to a rounded tip. Its root runs on inland under land that is land anyway.
    /// </summary>
    internal static float HeadlandDistance(in SeaCliffSite site, float x, float z)
    {
        var u = -site.Along(x, z);
        var v = site.Across(x, z);
        var tip = site.HalfWidth * 0.75f;
        if (u > site.Length - tip)
        {
            var du = u - (site.Length - tip);
            return MathF.Sqrt(du * du + v * v) - tip;
        }
        var half = MathUtils.Lerp(site.HalfWidth, tip, u / site.Length);
        return MathF.Max(MathF.Abs(v) - half, -u - 30f);
    }

    /// <summary>
    /// A land height after the sites' open cuts: a <see cref="SeaCliffSiteKind.Through"/> site's clearing sinks to one
    /// block over the sea behind its passage, between steep walls, and a cave's skylight shaft opens its columns down
    /// to the water. The identity off every site.
    /// </summary>
    internal static float CutHeight(float x, float z, float height)
    {
        Span<SeaCliffSite> sites = stackalloc SeaCliffSite[16];
        var count = InBox(x, z, x, z, sites);
        for (var k = 0; k < count; k++)
        {
            var site = sites[k];
            if (site.Kind == SeaCliffSiteKind.Through)
            {
                var dx = x - site.ClearingX;
                var dz = z - site.ClearingZ;
                var bowl = 1f - MathUtils.SmoothStep(site.Radius - 0.5f, site.Radius + SeaCliffConfig.ClearingWall,
                    MathF.Sqrt(dx * dx + dz * dz));
                if (bowl > 0f)
                    height = MathUtils.LerpUnclamped(height, MathF.Min(height, WorldGenerationConfig.SeaLevel + 1f), bowl);
            }
            else if (site.Kind == SeaCliffSiteKind.SeaCave && site.Skylight)
            {
                var dx = x - (site.X + site.DirX * site.Length);
                var dz = z - (site.Z + site.DirZ * site.Length);
                if (dx * dx + dz * dz <= SeaCliffConfig.CaveSkylightRadius * SeaCliffConfig.CaveSkylightRadius)
                    height = MathF.Min(height, WorldGenerationConfig.SeaLevel);
            }
        }
        return height;
    }

    private static SeaCliffSite Build((int X, int Z) key)
    {
        if (SeaCliffConfig.Enabled <= 0f || WorldSeed.Profile != WorldGenProfile.Dynamic) return default;
        var cell = SeaCliffConfig.SiteCellBlocks;
        var h = SplitMix64.Hash(key.X, key.Z, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(h, 0) >= SeaCliffConfig.SiteChance) return default;

        var x = (key.X + 0.25f + 0.5f * SplitMix64.Unit(h, 1)) * cell;
        var z = (key.Z + 0.25f + 0.5f * SplitMix64.Unit(h, 2)) * cell;
        if (!ProjectToCoast(ref x, ref z, out var dirX, out var dirZ)) return default;
        var margin = SeaCliffConfig.SiteCellMargin;
        if (x < key.X * cell + margin || x > (key.X + 1) * cell - margin
            || z < key.Z * cell + margin || z > (key.Z + 1) * cell - margin) return default;

        // The island fold can move the real shore off the continent's line: keep only sites where it does not
        var weight = BiomeClassifier.CoastOceanWeight(x, z, out _, out _, out _);
        if (MathF.Abs(weight - SeaCliffs.Shore) > 0.02f) return default;
        var region = SeaCliffs.Region(x, z, weight);
        if (region < SeaCliffConfig.SiteMinRegion) return default;
        // The face rises at least this far: the plateau is lerped from ground over the sea toward the top by the region
        var top = region * SeaCliffs.TopAbove(x, z) - 2f;
        if (top < SeaCliffConfig.SiteMinTop) return default;
        var room = top - SeaCliffConfig.RoofMin;

        var roll = SplitMix64.Unit(h, 3);
        var a = SplitMix64.Unit(h, 4);
        var b = SplitMix64.Unit(h, 5);
        var side = SplitMix64.Unit(h, 6) < 0.5f ? -1f : 1f;
        SeaCliffSite site;
        if (roll < SeaCliffConfig.ArchShare)
        {
            var length = MathUtils.LerpUnclamped(SeaCliffConfig.HeadlandMinLength, SeaCliffConfig.HeadlandMaxLength, a);
            var half = MathUtils.LerpUnclamped(SeaCliffConfig.HeadlandMinHalfWidth, SeaCliffConfig.HeadlandMaxHalfWidth, b);
            var span = MathUtils.LerpUnclamped(SeaCliffConfig.ArchMinHalfSpan, SeaCliffConfig.ArchMaxHalfSpan,
                SplitMix64.Unit(h, 7));
            var height = MathF.Min(SeaCliffConfig.ArchHeightShare * top, room);
            if (height < 5f) return default;
            site = new SeaCliffSite(SeaCliffSiteKind.Arch, x, z, dirX, dirZ, length, half, 0f, span, height, side,
                false, length + half + 2f);
            if (!IsSea(x - dirX * (length + 10f), z - dirZ * (length + 10f))) return default;
        }
        else if (roll < SeaCliffConfig.ArchShare + SeaCliffConfig.CaveShare)
        {
            var length = MathUtils.LerpUnclamped(SeaCliffConfig.CaveMinLength, SeaCliffConfig.CaveMaxLength, a);
            var radius = MathUtils.LerpUnclamped(SeaCliffConfig.CaveChamberMinRadius, SeaCliffConfig.CaveChamberMaxRadius, b);
            var height = MathF.Min(SeaCliffConfig.CaveChamberHeight, room);
            if (height < 4f) return default;
            var skylight = SplitMix64.Unit(h, 7) < SeaCliffConfig.CaveSkylightChance;
            site = new SeaCliffSite(SeaCliffSiteKind.SeaCave, x, z, dirX, dirZ, length, SeaCliffConfig.CaveMouthHalfWidth,
                radius, 0f, height, side, skylight, length + radius + SeaCliffConfig.CaveBend + 2f);
            if (!IsLand(x + dirX * (length + radius + 4f), z + dirZ * (length + radius + 4f))) return default;
        }
        else if (roll < SeaCliffConfig.ArchShare + SeaCliffConfig.CaveShare + SeaCliffConfig.CarveInShare)
        {
            var half = MathUtils.LerpUnclamped(SeaCliffConfig.CarveInMinHalfWidth, SeaCliffConfig.CarveInMaxHalfWidth, a);
            var depth = MathUtils.LerpUnclamped(SeaCliffConfig.CarveInMinDepth, SeaCliffConfig.CarveInMaxDepth, b);
            var height = MathF.Min(SeaCliffConfig.CarveInFrontHeight, room);
            if (height < 5f) return default;
            site = new SeaCliffSite(SeaCliffSiteKind.CarveIn, x, z, dirX, dirZ, 0f, half, 0f, depth, height, side,
                false, MathF.Max(half, depth) + SeaCliffConfig.CarveInShelfReach + 2f);
            if (!IsLand(x + dirX * (depth + 4f), z + dirZ * (depth + 4f))) return default;
        }
        else
        {
            var length = MathUtils.LerpUnclamped(SeaCliffConfig.ThroughMinLength, SeaCliffConfig.ThroughMaxLength, a);
            var radius = MathUtils.LerpUnclamped(SeaCliffConfig.ClearingMinRadius, SeaCliffConfig.ClearingMaxRadius, b);
            var height = MathF.Min(SeaCliffConfig.ThroughHeight, room);
            if (height < 3.5f) return default;
            site = new SeaCliffSite(SeaCliffSiteKind.Through, x, z, dirX, dirZ, length, SeaCliffConfig.ThroughHalfWidth,
                radius, 0f, height, side, false, length + 2f * radius + SeaCliffConfig.ClearingWall + 2f);
            // The clearing lies wholly on the cliff's land, inside the plateau's reach (coast weight above 0)
            var far = length + 2f * radius + SeaCliffConfig.ClearingWall;
            if (!IsLand(x + dirX * far, z + dirZ * far)) return default;
        }
        return site;
    }

    // Sea well past the shore and still inside the cliff coast's deep foot
    private static bool IsSea(float x, float z)
    {
        var weight = BiomeClassifier.CoastOceanWeight(x, z, out _, out _, out _);
        return weight > SeaCliffs.Shore + 0.08f && SeaCliffs.Region(x, z, weight) > 0.4f;
    }

    // Land of the cliff coast's plateau: under the shore, over the plateau's inner edge, and still on the cliff coast
    private static bool IsLand(float x, float z)
    {
        var weight = BiomeClassifier.CoastOceanWeight(x, z, out _, out _, out _);
        return weight < SeaCliffs.Shore - 0.05f && weight > 0.04f && SeaCliffs.Region(x, z, weight) > 0.4f;
    }

    /// <summary>
    /// Moves (x, z) onto the coast line by Newton steps on the continent noise and gives the unit direction inland
    /// (up the continent's gradient). False when the steps do not converge close by.
    /// </summary>
    private static bool ProjectToCoast(ref float x, ref float z, out float dirX, out float dirZ)
    {
        dirX = dirZ = 0f;
        const float step = 2f;
        var startX = x;
        var startZ = z;
        for (var i = 0; i < 12; i++)
        {
            var c = BiomeClassifier.ContinentAt(x, z);
            var gx = (BiomeClassifier.ContinentAt(x + step, z) - BiomeClassifier.ContinentAt(x - step, z)) / (2f * step);
            var gz = (BiomeClassifier.ContinentAt(x, z + step) - BiomeClassifier.ContinentAt(x, z - step)) / (2f * step);
            var g2 = gx * gx + gz * gz;
            if (g2 < 1e-14f) return false;
            var t = (CoastLine - c) / g2;
            var g = MathF.Sqrt(g2);
            dirX = gx / g;
            dirZ = gz / g;
            x += t * gx;
            z += t * gz;
            var dx = x - startX;
            var dz = z - startZ;
            if (dx * dx + dz * dz > SeaCliffConfig.SiteCellBlocks * SeaCliffConfig.SiteCellBlocks) return false;
            if (MathF.Abs(t) * g < 0.05f) return true;
        }
        return false;
    }

    private static float SolveCoastLine()
    {
        // OceanWeightOf(c) = 1 - SmoothStep(start, end, c): bisect SmoothStep(t) = 1 - Shore on 0..1
        float lo = 0f, hi = 1f;
        for (var i = 0; i < 40; i++)
        {
            var mid = 0.5f * (lo + hi);
            if (MathUtils.SmoothStep(mid) < 1f - SeaCliffs.Shore) lo = mid;
            else hi = mid;
        }
        return MathUtils.LerpUnclamped(WorldGenerationConfig.ContinentOceanStart, WorldGenerationConfig.ContinentOceanEnd,
            0.5f * (lo + hi));
    }
}
