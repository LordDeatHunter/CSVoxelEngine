using System;
using System.Threading;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// Lifted land (Dynamic only): irregular blocks of ordinary grass land pushed up whole, 4 to 15 blocks over the land
/// round them, so their top keeps the land's own surface (grass, trees, the hills' shape) while their sides are steep
/// faces of bare rock banded by the cliff strata, leaning out below the rim over a run of 0 to
/// <see cref="UplandsConfig.LiftedLandWallMaxRun"/> blocks that changes smoothly along the wall (<see cref="WallRun"/>);
/// about half tilt steeply as a whole, one side well above the other with a wall still standing on the low side, and a wide one is sometimes stepped by an inner block rising further.
/// One candidate per <see cref="UplandsConfig.LiftedLandCellBlocks"/> cell, kept with
/// <see cref="UplandsConfig.LiftedLandChance"/>, where its center and its rim all lie on dry grass land (no ocean, no
/// desert, no wetland) out of the spawn clearing and clear of a larger neighbor. The outline is a
/// <see cref="LobedOutline"/> jittered per column, so the rim is broken rock rather than a curve. The verdict reads only
/// the climate, never a height, so the land height (<see cref="Apply"/>, a term of <c>TerrainGenerator.LandHeightCore</c>)
/// reads it without recursion. The lift is added to the land height after the desert blend, never to the forest
/// profile a river measures its lowland by, so a river crossing a block cuts a gorge through it instead of drying up.
/// The exact identity off every block and in a Legacy world.
/// </summary>
internal static class LiftedLand
{
    private const int Salt = 0x4C494654;     // "LIFT"
    private const int RimSalt = 0x4C465231;  // "LFR1"
    private const int TierSalt = 0x4C465232; // "LFR2"
    private const int RunSalt = 0x4C465233;  // "LFR3"

    private static readonly GenerationalCache<(int X, int Z), LiftedLandSite> Cache =
        new(UplandsConfig.LiftedLandCacheCapacity, UplandsConfig.LiftedLandCacheGenerations);

    private static readonly Func<(int X, int Z), LiftedLandSite> BuildFor = static cell => Build(cell.X, cell.Z);

    /// <summary>The farthest a lifted column (its sloped wall foot included) can lie from its site's center.</summary>
    internal static readonly float MaxReach = ReachOf(UplandsConfig.LiftedLandMaxRadius) + UplandsConfig.LiftedLandWallMaxRun;

    private static bool Enabled => UplandsConfig.LiftedLandEnabled > 0f && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply(int, WorldGenProfile)"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        Cache.Clear();
        Interlocked.Increment(ref _epoch);
    }

    // The land height and the soil ask per column
    private static int _epoch = 1;
    [ThreadStatic] private static SiteSlots<LiftedLandSite>? t_slots;

    private static readonly Func<int, int, LiftedLandSite> SiteOf = SiteAt;
    private static readonly SiteRoll RollOf = static (int gx, int gz, out float x, out float z, out float reach) =>
        reach = TryRoll(gx, gz, out _, out x, out z, out var radius) ? ReachOf(radius) + UplandsConfig.LiftedLandWallMaxRun : 0f;

    /// <summary>The cached verdict of cell (gx, gz).</summary>
    internal static LiftedLandSite SiteAt(int gx, int gz) => Enabled ? Cache.GetOrAdd((gx, gz), BuildFor) : default;

    /// <summary>
    /// <paramref name="height"/> with the lift of the block holding (<paramref name="x"/>, <paramref name="z"/>) added,
    /// faded out by the ocean, desert, wetland and range weights there; <paramref name="height"/> itself, bit for bit,
    /// off every block or where the fade is 0.
    /// </summary>
    internal static float Apply(float x, float z, float height, float oceanWeight, float desertWeight, float wetland,
        float range)
    {
        if (!Enabled) return height;
        var gate = (1f - desertWeight) * (1f - wetland) * (1f - range)
                   * (1f - MathUtils.SmoothStep(0f, UplandsConfig.LiftedLandOceanFade, oceanWeight));
        if (gate <= 0f) return height;
        var lift = LiftAt(x, z, out _);
        return lift > 0f ? height + lift * gate : height;
    }

    /// <summary>
    /// The soil depth of column (<paramref name="x"/>, <paramref name="z"/>): <paramref name="soil"/>, cut to
    /// <see cref="UplandsConfig.LiftedLandWallSoil"/> on a block's rim (within <see cref="UplandsConfig.LiftedLandWallBand"/>
    /// of its outline or its tier's), so a wall shows rock under a thin grass lip, and to 0 (bare rock) on the sloped
    /// face below a rim.
    /// </summary>
    internal static int WallSoil(float x, float z, int soil)
    {
        if (!Enabled || LiftAt(x, z, out var wall) <= 0f) return soil;
        if (wall < 0f) return 0;
        return wall < UplandsConfig.LiftedLandWallBand ? Math.Min(soil, UplandsConfig.LiftedLandWallSoil) : soil;
    }

    /// <summary>
    /// Whether column (<paramref name="x"/>, <paramref name="z"/>) lies on the sloped rock face below a block's rim:
    /// bare rock that wears the wall's own plain stone (the arid strata leave it alone).
    /// </summary>
    internal static bool OnFace(float x, float z) => LiftAt(x, z, out var wall) > 0f && wall < 0f;

    /// <summary>
    /// The lift of the block holding (<paramref name="x"/>, <paramref name="z"/>), 0 off every block, and how far the
    /// column lies inside the nearest rim it stands on top of (<paramref name="wall"/>), or, negative, how far it lies
    /// out on the sloped face below a rim (the outer rim's or the tier's).
    /// </summary>
    internal static float LiftAt(float x, float z, out float wall)
    {
        wall = float.MaxValue;
        if (!Enabled) return 0f;
        const int cell = UplandsConfig.LiftedLandCellBlocks;
        TerrainSites.CellRange(x, cell, MaxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, cell, MaxReach, out var minZ, out var maxZ);
        var ix = (int)MathF.Floor(x);
        var iz = (int)MathF.Floor(z);
        var slots = t_slots ??= new SiteSlots<LiftedLandSite>(RollOf, SiteOf);
        var epoch = _epoch;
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

            var distance = MathF.Sqrt(distance2);
            var outline = site.Radius * site.Outline.Factor(dx, dz);
            var rim = outline + 2f * UplandsConfig.LiftedLandRimJitter * LobedOutline.Jitter(ix, iz, RimSalt);
            var lift = MathF.Max(1f, site.Rise + (site.TiltX * dx + site.TiltZ * dz) / site.Radius);
            if (distance >= rim)
            {
                // The sloped face below the rim, measured from the smooth outline (so it falls off monotonically along
                // a heading whatever the per-column jitter does to the rim) with its run read at the outline point
                var outside = distance - outline;
                if (outside >= UplandsConfig.LiftedLandWallMaxRun) continue;
                var face = lift * Batter(outside, RunAt(site, dx, dz, distance, outline));
                if (face < 1f) continue;
                wall = MathF.Min(rim - distance, -FaceEpsilon);
                return face;
            }

            wall = rim - distance;
            if (site.TierRise <= 0f) return lift;
            var tierOutline = site.Radius * site.TierShare * site.TierOutline.Factor(dx, dz);
            var tierRim = tierOutline + 2f * UplandsConfig.LiftedLandRimJitter * LobedOutline.Jitter(ix, iz, TierSalt);
            if (distance >= tierRim)
            {
                var outside = distance - tierOutline;
                if (outside >= UplandsConfig.LiftedLandWallMaxRun) return lift;
                var step = site.TierRise * Batter(outside, RunAt(site, dx, dz, distance, tierOutline));
                if (step >= 1f) wall = MathF.Min(tierRim - distance, -FaceEpsilon);
                return lift + step;
            }
            wall = MathF.Min(wall, tierRim - distance);
            return lift + site.TierRise;
        }
        return 0f;
    }

    /// <summary>
    /// The share of a rim's lift a column <paramref name="outside"/> blocks out from it keeps on a wall whose face runs
    /// out <paramref name="run"/> blocks: 1 at the rim, falling off as (1 - t)^<see cref="UplandsConfig.LiftedLandWallRunCurve"/>
    /// (steepest just under the rim) to 0 at the foot; 0 everywhere outside a sheer wall (run 0).
    /// </summary>
    internal static float Batter(float outside, float run)
    {
        if (outside <= 0f) return 1f;
        if (outside >= run) return 0f;
        return MathF.Pow(1f - outside / run, UplandsConfig.LiftedLandWallRunCurve);
    }

    /// <summary>
    /// The horizontal run (0..<see cref="UplandsConfig.LiftedLandWallMaxRun"/>) of a wall's sloped face at rim point
    /// (<paramref name="x"/>, <paramref name="z"/>): two octaves of hashed value noise, smooth along the wall, so some
    /// stretches stand sheer and others spread wide. A pure function of the point and the seed.
    /// </summary>
    internal static float WallRun(float x, float z)
    {
        var n = MathUtils.Lerp(ValueNoise(x, z, UplandsConfig.LiftedLandWallRunPeriod, RunSalt),
            ValueNoise(x, z, UplandsConfig.LiftedLandWallRunDetailPeriod, RunSalt + 1), UplandsConfig.LiftedLandWallRunDetail);
        return UplandsConfig.LiftedLandWallMaxRun
               * MathUtils.SmoothStep(UplandsConfig.LiftedLandWallRunLow, UplandsConfig.LiftedLandWallRunHigh, n);
    }

    // The run at the outline point on the column's heading, so it holds along the whole face below one rim point
    private static float RunAt(LiftedLandSite site, float dx, float dz, float distance, float outline) =>
        WallRun(site.X + dx / distance * outline, site.Z + dz / distance * outline);

    /// <summary>Smooth hashed value noise in 0..1, one lattice value per <paramref name="period"/> blocks.</summary>
    internal static float ValueNoise(float x, float z, float period, int salt)
    {
        var px = x / period;
        var pz = z / period;
        var cx = (int)MathF.Floor(px);
        var cz = (int)MathF.Floor(pz);
        var fx = MathUtils.SmoothStep(px - cx);
        var fz = MathUtils.SmoothStep(pz - cz);
        var near = MathUtils.LerpUnclamped(Lattice(cx, cz, salt), Lattice(cx + 1, cz, salt), fx);
        var far = MathUtils.LerpUnclamped(Lattice(cx, cz + 1, salt), Lattice(cx + 1, cz + 1, salt), fx);
        return MathUtils.LerpUnclamped(near, far, fz);
    }

    private static float Lattice(int x, int z, int salt) =>
        SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ salt), 0);

    /// <summary>
    /// Whether a block's rim (or its tier's) runs within <paramref name="radius"/> of (<paramref name="x"/>,
    /// <paramref name="z"/>): the lift at the center and on two rings round it is not all one step. The gate that keeps a
    /// feature shaped for a gentle slope (a hill outcrop) off a steep wall.
    /// </summary>
    internal static bool CrossesRim(float x, float z, float radius)
    {
        if (!Enabled) return false;
        var center = LiftAt(x, z, out _);
        for (var ring = 1; ring <= 2; ring++)
        {
            var r = radius * ring / 2f;
            var points = 8 * ring;
            for (var k = 0; k < points; k++)
            {
                var angle = k * MathF.Tau / points;
                var lift = LiftAt(x + MathF.Cos(angle) * r, z + MathF.Sin(angle) * r, out _);
                if (MathF.Abs(lift - center) >= RimStep) return true;
            }
        }
        return false;
    }

    // A face column's wall depth is at most this far below 0, so it reads as off the top even right on the rim
    private const float FaceEpsilon = 1e-3f;

    // A lift difference at least this large between two samples is a rim between them, or a sloped block's sharp grade
    // (a slope-shaped feature stays off that too)
    private const float RimStep = 2.5f;

    private static float ReachOf(float radius) =>
        radius * (1f + UplandsConfig.LiftedLandLobing) + UplandsConfig.LiftedLandRimJitter + 1f;

    // The block cell (gx, gz) would hold, before its verdict
    private static bool TryRoll(int gx, int gz, out ulong hash, out float x, out float z, out float radius)
    {
        var rolled = TerrainSites.TryRoll(gx, gz, UplandsConfig.LiftedLandCellBlocks, Salt, UplandsConfig.LiftedLandChance,
            UplandsConfig.LiftedLandRadiusSkew, out hash, out x, out z, out var size);
        radius = MathUtils.Lerp(UplandsConfig.LiftedLandMinRadius, UplandsConfig.LiftedLandMaxRadius, size);
        return rolled;
    }

    private static LiftedLandSite Build(int gx, int gz)
    {
        const int cell = UplandsConfig.LiftedLandCellBlocks;
        const float chance = UplandsConfig.LiftedLandChance;
        const float skew = UplandsConfig.LiftedLandRadiusSkew;
        if (!TryRoll(gx, gz, out var hash, out var x, out var z, out var radius)) return default;
        var reach = ReachOf(radius);
        var clear = UplandsConfig.LiftedLandSpawnClearRadius + reach;
        if (x * x + z * z < clear * clear) return default;
        if (TerrainSites.YieldsToSizedNeighbor(gx, gz, hash, x, z, reach, ReachOf(UplandsConfig.LiftedLandMinRadius),
                MaxReach, UplandsConfig.LiftedLandGap, cell, Salt, chance, skew))
            return default;

        // Dry grass land at the center and all round the rim, clear of every rock tower and its open meadow
        if (!OnGrassLand(x, z)) return default;
        if (RockTowers.IsNear(x, z, reach + UplandsConfig.LiftedLandGap)) return default;
        if (RangeSites.IsNear(x, z, reach + UplandsConfig.LiftedLandGap)) return default;
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(x, z, reach, k, out var rx, out var rz);
            if (!OnGrassLand(rx, rz)) return default;
        }

        var rise = MathUtils.Lerp(UplandsConfig.LiftedLandMinRise, UplandsConfig.LiftedLandMaxRise, SplitMix64.Unit(hash, 4));
        var tiltAngle = SplitMix64.Unit(hash, 5) * MathF.Tau;
        // Tilt is blocks of lift per radius: the flat blocks keep a barely-there tilt, the sloped ones lean as a whole
        // on a sharp grade (capped on a wide block, so its high side does not tower over the land)
        var tilt = 0.5f * UplandsConfig.LiftedLandMaxTilt * SplitMix64.Unit(hash, 6);
        if (IsSloped(hash))
        {
            tilt = MathF.Min(UplandsConfig.LiftedLandMaxSlopeTilt, radius * MathUtils.Lerp(
                UplandsConfig.LiftedLandMinSlope, UplandsConfig.LiftedLandMaxSlope, SplitMix64.Unit(hash, 23)));
            // The low side (out to the farthest lobe) still stands MinRise over the land, so the rim stays a wall
            rise = MathF.Max(rise, tilt * (1f + UplandsConfig.LiftedLandLobing) + UplandsConfig.LiftedLandMinRise);
        }
        var tierShare = 0f;
        var tierRise = 0f;
        if (radius >= UplandsConfig.LiftedLandTierMinRadius && SplitMix64.Unit(hash, 7) < UplandsConfig.LiftedLandTierChance)
        {
            tierShare = MathUtils.Lerp(UplandsConfig.LiftedLandTierMinShare, UplandsConfig.LiftedLandTierMaxShare,
                SplitMix64.Unit(hash, 8));
            tierRise = MathUtils.Lerp(UplandsConfig.LiftedLandTierMinRise, UplandsConfig.LiftedLandTierMaxRise,
                SplitMix64.Unit(hash, 9));
        }
        return new LiftedLandSite(true, x, z, radius, reach, rise, MathF.Cos(tiltAngle) * tilt,
            MathF.Sin(tiltAngle) * tilt, tierShare, tierRise,
            new LobedOutline(hash, 10, UplandsConfig.LiftedLandLobing),
            new LobedOutline(hash, 16, UplandsConfig.LiftedLandLobing));
    }

    private static bool IsSloped(ulong hash) => SplitMix64.Unit(hash, 22) < UplandsConfig.LiftedLandSlopeChance;

    /// <summary>Whether (x, z) is land of a grass-filled biome, clear of the sea's and the desert's blends.</summary>
    internal static bool OnGrassLand(float x, float z)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        return ocean == 0f && desert == 0f && BiomeTraits.GrassFilled(biome);
    }
}
