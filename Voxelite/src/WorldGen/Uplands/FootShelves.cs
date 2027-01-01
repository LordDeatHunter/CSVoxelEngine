using System;
using System.Threading;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// Foot shelves (Dynamic only): small flat grass shelves standing 4 to 8 blocks over the land, held up by a rough boulder
/// wall on the side that faces downhill (a third to half of the outline) and stepped down to the land one block at a time
/// on the others, so they are walked up from any grassy side. Common round the foot of the craggy ranges
/// (<see cref="CraggyRanges"/>), where neighbors overlap into a staggered stair toward the mountain, and rare elsewhere.
/// A shelf only ever raises the land to its own surface (<see cref="Apply"/>, the higher of the two), the exact identity
/// where it does not stand over it. The cached verdict reads the climate and
/// <see cref="TerrainGenerator.ShelfFreeLandHeight"/>, which leaves this term out, so nothing recurses through it. A pure
/// function of position and the seed, safe on any thread.
/// </summary>
internal static class FootShelves
{
    private const int Salt = 0x53484C46;        // "SHLF"
    private const int BulgeSalt = 0x53484C31;   // "SHL1"
    private const int DropSalt = 0x53484C32;    // "SHL2"
    private const int LipSalt = 0x53484C33;     // "SHL3"

    private static readonly GenerationalCache<(int X, int Z), FootShelfSite> Cache =
        new(FootShelfConfig.CacheCapacity, FootShelfConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), FootShelfSite> BuildFor = Build;

    /// <summary>The farthest a raised column can lie from its shelf's middle.</summary>
    internal static readonly float MaxReach = ReachOf(FootShelfConfig.MaxRadius);

    internal static bool Active => FootShelfConfig.Enabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        Cache.Clear();
        Interlocked.Increment(ref _epoch);
    }

    /// <summary>The cached verdict of cell (gx, gz).</summary>
    internal static FootShelfSite SiteAt(int gx, int gz) => Active ? Cache.GetOrAdd((gx, gz), BuildFor) : default;

    // The land height asks per column, and a verdict costs a score of land heights
    private static int _epoch = 1;
    [ThreadStatic] private static SiteSlots<FootShelfSite>? t_slots;

    private static readonly Func<int, int, FootShelfSite> SiteOf = SiteAt;
    private static readonly SiteRoll RollOf = static (int gx, int gz, out float x, out float z, out float reach) =>
        reach = TryRoll(gx, gz, out _, out x, out z, out var radius) ? ReachOf(radius) : 0f;

    /// <summary><paramref name="height"/> brought up to the shelf at (x, z); <paramref name="height"/> itself, bit for bit,
    /// where none stands over it.</summary>
    internal static float Apply(float x, float z, float height)
    {
        var shelf = Sample(x, z);
        return shelf.Raises(height) ? shelf.Height : height;
    }

    /// <summary>The highest shelf surface at column (x, z); default off every shelf and in a Legacy world.</summary>
    internal static FootShelfColumn Sample(float x, float z)
    {
        if (!Active) return default;
        TerrainSites.CellRange(x, FootShelfConfig.CellBlocks, MaxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, FootShelfConfig.CellBlocks, MaxReach, out var minZ, out var maxZ);
        var slots = t_slots ??= new SiteSlots<FootShelfSite>(RollOf, SiteOf);
        var epoch = _epoch;
        var best = default(FootShelfColumn);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            ref var slot = ref slots.At(gx, gz, epoch);
            var dx = x - slot.X;
            var dz = z - slot.Z;
            var distance2 = dx * dx + dz * dz;
            if (distance2 >= slot.Reach * slot.Reach) continue;
            ref readonly var site = ref slots.Judged(ref slot).Site;
            if (!site.Exists) continue;
            var column = ColumnOf(site, x, z, dx, dz, MathF.Sqrt(distance2));
            if (!best.Exists || column.Height > best.Height) best = column;
        }
        return best;
    }

    // Flat inside the outline, then down: gently on the grassy sides, over rough boulders on the wall
    private static FootShelfColumn ColumnOf(in FootShelfSite site, float x, float z, float dx, float dz, float distance)
    {
        var outside = distance - site.Radius * site.Outline.Factor(dx, dz);
        var wall = WallShare(site, dx, dz);
        if (wall <= 0f)
            return new FootShelfColumn(true, site.Top - MathF.Max(outside, 0f) * FootShelfConfig.SkirtGrade, false);

        const float period = FootShelfConfig.BoulderPeriod;
        outside -= wall * FootShelfConfig.BoulderBulge * (2f * LiftedLand.ValueNoise(x, z, period, BulgeSalt) - 1f);
        var rock = wall > 0.5f
                   && outside > -FootShelfConfig.WallLip * LiftedLand.ValueNoise(x, z, period, LipSalt);
        if (outside <= 0f) return new FootShelfColumn(true, site.Top, rock);
        var drop = outside * MathUtils.Lerp(FootShelfConfig.SkirtGrade, FootShelfConfig.WallGrade, wall)
                   + wall * MathF.Min(outside, 1f) * FootShelfConfig.BoulderDrop
                   * LiftedLand.ValueNoise(x, z, period, DropSalt);
        return new FootShelfColumn(true, site.Top - drop, rock);
    }

    /// <summary>0..1 how much of the outline toward offset (dx, dz) is boulder wall: 1 across the wall, easing to 0 past
    /// its ends.</summary>
    internal static float WallShare(in FootShelfSite site, float dx, float dz)
    {
        var turn = MathF.Abs(MathF.IEEERemainder(MathF.Atan2(dz, dx) - site.WallAngle, MathF.Tau));
        return 1f - MathUtils.SmoothStep(site.WallHalfAngle - FootShelfConfig.WallEndAngle, site.WallHalfAngle, turn);
    }

    // The outline's farthest lobe and the longest run of grassy steps down from the tallest rise
    private static float ReachOf(float radius) => radius * (1f + FootShelfConfig.Lobing)
                                                  + FootShelfConfig.MaxWall / FootShelfConfig.SkirtGrade;

    // The shelf cell (gx, gz) would hold, before its verdict
    private static bool TryRoll(int gx, int gz, out ulong hash, out float x, out float z, out float radius)
    {
        var rolled = TerrainSites.TryRoll(gx, gz, FootShelfConfig.CellBlocks, Salt, FootShelfConfig.NearChance, 1f,
            out hash, out x, out z, out var size);
        radius = MathUtils.Lerp(FootShelfConfig.MinRadius, FootShelfConfig.MaxRadius, size);
        return rolled;
    }

    private static FootShelfSite Build((int X, int Z) cell)
    {
        if (!TryRoll(cell.X, cell.Z, out var hash, out var x, out var z, out var radius)) return default;
        var reach = ReachOf(radius);
        var clear = FootShelfConfig.SpawnClearRadius + reach;
        if (x * x + z * z < clear * clear) return default;
        if (!CraggyRanges.IsNear(x, z, FootShelfConfig.NearBlocks) && !TrailRanges.IsNear(x, z, FootShelfConfig.NearBlocks)
            && SplitMix64.Unit(hash, 5) >= FootShelfConfig.FarChance / FootShelfConfig.NearChance) return default;
        if (CraggyRanges.IsNear(x, z, -FootShelfConfig.ApronBlocks) || TrailRanges.IsNear(x, z, reach)
            || Alps.AlpineRegions.IsNear(x, z, reach)) return default;
        if (!HoldsShelf(x, z)) return default;
        if (WildMassifs.IsNear(x, z, reach + FootShelfConfig.LandmarkGap)
            || RockTowers.IsNear(x, z, reach + FootShelfConfig.LandmarkGap)) return default;

        // The ground round the outline: how far it falls, and which way
        var outline = new LobedOutline(hash, 10, FootShelfConfig.Lobing);
        var middle = TerrainGenerator.ShelfFreeLandHeight(x, z);
        var low = middle;
        var high = middle;
        var fallX = 0f;
        var fallZ = 0f;
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(x, z, radius, k, out var rimX, out var rimZ);
            TerrainSites.RimPoint(x, z, radius + FootShelfConfig.FootBlocks, k, out var footX, out var footZ);
            if (!HoldsShelf(rimX, rimZ) || !HoldsShelf(footX, footZ)) return default;
            var ground = TerrainGenerator.ShelfFreeLandHeight(rimX, rimZ);
            low = MathF.Min(low, ground);
            high = MathF.Max(high, ground);
            fallX += (rimX - x) * (middle - ground);
            fallZ += (rimZ - z) * (middle - ground);
        }
        if (high - low > FootShelfConfig.MaxGroundSpread) return default;
        var top = MathF.Floor(middle + MathUtils.Lerp(FootShelfConfig.MinRise, FootShelfConfig.MaxRise,
            SplitMix64.Unit(hash, 6))) + 0.5f;
        if (top - low > FootShelfConfig.MaxWall) return default;

        var angle = high - low < 1.5f ? SplitMix64.Unit(hash, 7) * MathF.Tau
            : MathF.Atan2(fallZ, fallX) + FootShelfConfig.WallTurn * (2f * SplitMix64.Unit(hash, 7) - 1f);
        var half = MathUtils.Lerp(FootShelfConfig.MinWallHalfAngle, FootShelfConfig.MaxWallHalfAngle,
            SplitMix64.Unit(hash, 8));
        return new FootShelfSite(true, x, z, radius, reach, top, angle, half, outline);
    }

    // Dry grass land off every river
    private static bool HoldsShelf(float x, float z) =>
        LiftedLand.OnGrassLand(x, z) && BiomeClassifier.WetlandWeight(x, z, 0f) <= 0f
        && WaterBodies.RiverClearance(x, z) >= FootShelfConfig.MinRiverClearance;
}
