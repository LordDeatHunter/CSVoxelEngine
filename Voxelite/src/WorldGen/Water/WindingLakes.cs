using System;
using System.Collections.Generic;
using System.Threading;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// The winding lakes of a Dynamic world: long, narrow, meandering lakes in the style of a mountain reservoir, snaking for
/// a kilometer or more with side arms, bays, headlands and wooded islets, deep in the middle. Each
/// <see cref="BigWaterConfig.WindingLakeCellBlocks"/> cell rolls at most one candidate through the shared hashed-site
/// rule (<see cref="TerrainSites"/>); its verdict (<see cref="BuildSite"/>) is cached per cell and read only by columns
/// within its reach.
/// <para>
/// A winding lake does not look for a basin: it cuts one. Its water stands at the sea level, so it meets the sea, the
/// lowland rivers and the wetlands at their own level; the land is pressed into it by <see cref="Carve"/>, a term of the
/// shared land height (<see cref="TerrainGenerator.LandHeight"/>, and the valley-free profile the river levels and great
/// lakes measure), so the far LOD, the minimap, the river levels and every rim sample see the lake. Under the water the
/// bowl drops to <see cref="WindingLakeSite.Depth"/>; past it the land is cut down to a flank rising ever steeper, so in
/// mountains the lake lies in a steep gorge between forested slopes and in lowland the cut ends within a few blocks of
/// the shore. A raised river reaching the gorge steps down its flank (<see cref="HighRivers"/> reads the carved land),
/// and its last step against the lake is sealed like any other (<see cref="WaterSeal"/>).
/// </para>
/// <para>
/// Acceptance reads only the climate (<see cref="BiomeClassifier"/>), the relief land height
/// (<see cref="TerrainGenerator.ReliefLandHeight(float, float)"/>, which scores each lay of a lake by how high its flanks
/// stand), the massif and lone-peak verdicts and the volcano sites, none of which reads the full land height, so it never
/// recurses. Ponds and great lakes yield to a winding lake's
/// footprint (<see cref="NearFootprint"/>). Every output is the exact identity (the land unchanged, weight and guard 0)
/// in a Legacy world, inside <see cref="BigWaterConfig.WindingLakeSpawnClear"/> and outside every accepted footprint.
/// </para>
/// </summary>
internal static class WindingLakes
{
    // Salts the cell hash ("WIND") so it never correlates with another SplitMix64.Hash user
    private const int Salt = 0x57494E44;

    private const int ReachCount = 1 + BigWaterConfig.WindingLakeMaxArms;

    // The arms bend at half the main reach's wavelengths, with the same amplitude shares
    private const float ArmWaveShare = 0.5f;

    // The widest the water of a reach of nominal half-width 1 grows: the width noise's top times the bays'
    private const float WidthGrowth = BigWaterConfig.WindingLakeWidthMax * (1f + BigWaterConfig.WindingLakeBayAmplitude);

    // How far past its center line a reach changes the land: its widest water plus the flank (the guard, at most two
    // guard bands past the water, lies inside the flank)
    private const float MaxMargin = BigWaterConfig.WindingLakeMaxHalfWidth * WidthGrowth + BigWaterConfig.WindingLakeFlankReach;

    private const float MaxBend = BigWaterConfig.WindingLakeBend1Max * BigWaterConfig.WindingLakeWave1Max
                                  + BigWaterConfig.WindingLakeBend2Max * BigWaterConfig.WindingLakeWave2Max;

    // An arm starts on the main line and runs its whole length out from there
    private const float ArmExtent = 1.8f * BigWaterConfig.WindingLakeArmMaxHalfLength + ArmWaveShare * MaxBend;

    /// <summary>The farthest from its rolled center any column a site changes can lie.</summary>
    internal const float MaxReach = BigWaterConfig.WindingLakeJitter * 1.4143f + BigWaterConfig.WindingLakeMaxHalfLength
                                    + MaxBend + ArmExtent + MaxMargin;

    private static bool Active => WorldSeed.Profile == WorldGenProfile.Dynamic && BigWaterConfig.WindingLakesEnabled
                                                                             && WorldGenerationConfig.LakesAndRiversEnabled;

    private static readonly GenerationalCache<(int X, int Z), WindingLakeSite> Cache =
        new(BigWaterConfig.WindingLakeSiteCacheCapacity, BigWaterConfig.WindingLakeSiteCacheGenerations);

    private static readonly Func<(int X, int Z), WindingLakeSite> BuildSiteFor = BuildSite;

    /// <summary>The cached verdict of cell (<paramref name="gx"/>, <paramref name="gz"/>).</summary>
    internal static WindingLakeSite SiteAt(int gx, int gz) => Cache.GetOrAdd((gx, gz), BuildSiteFor);

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCaches()
    {
        Cache.Clear();
        ProspectCache.Clear();
        Interlocked.Increment(ref _epoch);
    }

    // The land height asks per column for every cell a lake kilometers long could reach it from
    private static int _epoch = 1;
    [ThreadStatic] private static SiteSlots<WindingLakeSite>? t_slots;

    private static readonly Func<int, int, WindingLakeSite> SiteOf = SiteAt;
    private static readonly SiteRoll RollOf = static (int gx, int gz, out float x, out float z, out float reach) =>
        reach = TryRoll(gx, gz, out _, out x, out z, out var size) ? NominalReach(size) : 0f;

    private static readonly GenerationalCache<(int X, int Z), WindingLakeSite[]> ProspectCache =
        new(BigWaterConfig.WindingLakeSiteCacheCapacity, BigWaterConfig.WindingLakeSiteCacheGenerations);

    private static readonly Func<(int X, int Z), WindingLakeSite[]> BuildProspectsFor = BuildProspects;

    /// <summary>
    /// Whether any lay the climate lets a cell's lake take, chosen or not, brings its water and flanks within
    /// <paramref name="distance"/> of (x, z). Read by the craggy ranges, which stand along a lake and never in it: it asks
    /// for no height, massif or peak, whose verdicts read the ranges, so it never recurses through them. False in a Legacy
    /// world.
    /// </summary>
    internal static bool MayLieNear(float x, float z, float distance)
    {
        if (!Active) return false;
        TerrainSites.CellRange(x, BigWaterConfig.WindingLakeCellBlocks, MaxReach + distance, out var minX, out var maxX);
        TerrainSites.CellRange(z, BigWaterConfig.WindingLakeCellBlocks, MaxReach + distance, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
            foreach (var site in ProspectCache.GetOrAdd((gx, gz), BuildProspectsFor))
                for (var k = 0; k < ReachCount; k++)
                {
                    var r = site.ReachAt(k);
                    if (r.Exists && r.Distance(x, z, out _) < MarginOf(r) + distance) return true;
                }
        return false;
    }

    private static WindingLakeSite[] BuildProspects((int X, int Z) cell)
    {
        if (!TryRoll(cell.X, cell.Z, out var hash, out var centerX, out var centerZ, out var size)
            || !ClearsSpawn(centerX, centerZ, size)) return [];
        var prospects = new List<WindingLakeSite>();
        for (var t = 0; t < BigWaterConfig.WindingLakeLays; t++)
        {
            var site = Compose(hash, t, centerX, centerZ, size);
            if (ClimateHolds(site)) prospects.Add(site);
        }
        return [.. prospects];
    }

    private static bool ClearsSpawn(float centerX, float centerZ, float size) =>
        MathF.Sqrt(centerX * centerX + centerZ * centerZ) - NominalReach(size) >= BigWaterConfig.WindingLakeSpawnClear;

    // The largest reach of a candidate whose size roll is `size`, before its verdict: what the spacing and the per-column
    // cull use
    private static float NominalReach(float size) =>
        BigWaterConfig.WindingLakeJitter * 1.4143f + HalfLengthFor(size) + MaxBend + ArmExtent + MaxMargin;

    private static float HalfLengthFor(float size) =>
        MathUtils.Lerp(BigWaterConfig.WindingLakeMinHalfLength, BigWaterConfig.WindingLakeMaxHalfLength, size);

    private static bool TryRoll(int gx, int gz, out ulong hash, out float centerX, out float centerZ, out float size) =>
        TerrainSites.TryRoll(gx, gz, BigWaterConfig.WindingLakeCellBlocks, Salt, BigWaterConfig.WindingLakeChance, 1f,
            out hash, out centerX, out centerZ, out size);

    /// <summary>
    /// The winding lake of a cell, or <c>default</c>. The roll must pass and the whole footprint must stay out of the
    /// spawn clearing. Neighbors are not spaced apart: where two footprints meet, each column takes the lake whose water
    /// is nearest (<see cref="TryNearest"/>), so two lakes join into one system. The lake is then laid
    /// <see cref="BigWaterConfig.WindingLakeLays"/> ways (an angle and a shifted center each); a lay is kept when along every
    /// reach's center line and its two shores the climate holds water (no ocean weight, no desert weight past
    /// <see cref="BigWaterConfig.WindingLakeMaxDesert"/>, no Charred land or province near its line, no snow on its shores) with no volcano cone,
    /// massif or lone peak inside the water's reach plus the flank, and the kept lay whose flanks stand highest wins.
    /// </summary>
    internal static WindingLakeSite BuildSite((int X, int Z) cell)
    {
        if (!TryRoll(cell.X, cell.Z, out var hash, out var centerX, out var centerZ, out var size)) return default;
        if (!ClearsSpawn(centerX, centerZ, size)) return default;

        // Several lays of the same lake (an angle and a shift of its center each): the one whose flanks stand highest
        // wins, so a lake prefers to wind along a valley between high ground
        var best = default(WindingLakeSite);
        var bestScore = float.NegativeInfinity;
        for (var t = 0; t < BigWaterConfig.WindingLakeLays; t++)
        {
            var site = Compose(hash, t, centerX, centerZ, size);
            if (!IsKept(site, centerX, centerZ)) continue;
            var score = FlankScore(site.Main);
            if (score <= bestScore) continue;
            best = site;
            bestScore = score;
        }
        return best;
    }

    // Lay `t` of a cell's lake: an angle and a shift of its center, the main reach and its arms
    private static WindingLakeSite Compose(ulong hash, int t, float centerX, float centerZ, float size)
    {
        var halfWidth = MathUtils.Lerp(BigWaterConfig.WindingLakeMinHalfWidth, BigWaterConfig.WindingLakeMaxHalfWidth,
            SplitMix64.Unit(hash, 5));
        var depth = MathUtils.Lerp(BigWaterConfig.WindingLakeMinDepth, BigWaterConfig.WindingLakeMaxDepth,
            SplitMix64.Unit(hash, 50));
        var islets = MathUtils.Lerp(BigWaterConfig.WindingLakeIsletMinThreshold, BigWaterConfig.WindingLakeIsletMaxThreshold,
            SplitMix64.Unit(hash, 51));
        var lay = 60 + 3 * t;
        var angle = SplitMix64.Unit(hash, lay) * MathF.Tau;
        var x = centerX + (SplitMix64.Unit(hash, lay + 1) * 2f - 1f) * BigWaterConfig.WindingLakeJitter;
        var z = centerZ + (SplitMix64.Unit(hash, lay + 2) * 2f - 1f) * BigWaterConfig.WindingLakeJitter;
        var halfLength = HalfLengthFor(size);

        var main = MakeReach(hash, 6, x, z, angle, halfLength, halfWidth, 1f);
        var arm0 = default(LakeReach);
        var arm1 = default(LakeReach);
        for (var a = 0; a < BigWaterConfig.WindingLakeMaxArms; a++)
        {
            var i = 20 + a * 10;
            if (SplitMix64.Unit(hash, i) >= BigWaterConfig.WindingLakeArmChance) continue;
            var (bx, bz) = main.PointAt((SplitMix64.Unit(hash, i + 1) * 2f - 1f) * 0.6f * main.HalfLength);
            var side = SplitMix64.Unit(hash, i + 2) < 0.5f ? -1f : 1f;
            var armAngle = angle + side * MathUtils.Lerp(0.6f, 1.4f, SplitMix64.Unit(hash, i + 3));
            var armHalf = MathUtils.Lerp(BigWaterConfig.WindingLakeArmMinHalfLength,
                BigWaterConfig.WindingLakeArmMaxHalfLength, SplitMix64.Unit(hash, i + 4));
            // The arm's near end lies in the main water, so the two join without a sill
            var ax = bx + MathF.Cos(armAngle) * armHalf * 0.8f;
            var az = bz + MathF.Sin(armAngle) * armHalf * 0.8f;
            var arm = MakeReach(hash, i + 5, ax, az, armAngle, armHalf,
                halfWidth * BigWaterConfig.WindingLakeArmWidthShare, ArmWaveShare);
            if (a == 0) arm0 = arm;
            else arm1 = arm;
        }

        var reach = 0f;
        var site = new WindingLakeSite(true, depth, islets, 0f, main, arm0, arm1);
        for (var k = 0; k < ReachCount; k++)
        {
            var r = site.ReachAt(k);
            if (!r.Exists) continue;
            var dx = r.X - centerX;
            var dz = r.Z - centerZ;
            reach = MathF.Max(reach, MathF.Sqrt(dx * dx + dz * dz) + r.LineReach + MarginOf(r));
        }
        return site with { Reach = reach };
    }

    // Whether a lay stands: its ground holds water and no volcano, relief landmark or wild massif stands in it. The craggy
    // ranges keep off every lay by themselves (MayLieNear)
    private static bool IsKept(in WindingLakeSite site, float centerX, float centerZ) =>
        ClimateHolds(site) && !MeetsCone(site) && !MeetsReliefSite(site, centerX, centerZ, site.Reach)
        && !WildMassifs.IsNear(centerX, centerZ, site.Reach);

    private static bool ClimateHolds(in WindingLakeSite site)
    {
        for (var k = 0; k < ReachCount; k++)
            if (site.ReachAt(k) is { Exists: true } r && !ClimateHolds(r)) return false;
        return true;
    }

    private static bool MeetsCone(in WindingLakeSite site)
    {
        for (var k = 0; k < ReachCount; k++)
        {
            if (site.ReachAt(k) is not { Exists: true } r) continue;
            var shore = r.HalfWidth * WidthGrowth;
            foreach (var (px, pz) in LinePoints(r, shore))
                if (VolcanoSites.IntersectsConeDisc(px, pz, shore + BigWaterConfig.WindingLakeFlankReach)) return true;
        }
        return false;
    }

    // The mean relief height a reach's two flanks stand at, sampled past its widest water along its length; the relief
    // profile never sees a winding lake, so the score reads the land the lake will cut
    private static float FlankScore(in LakeReach reach)
    {
        var side = reach.HalfWidth * WidthGrowth + 16f;
        var sum = 0f;
        var count = 0;
        for (var u = -reach.HalfLength; u <= reach.HalfLength; u += 64f)
        {
            var (px, pz) = reach.PointAt(u);
            sum += TerrainGenerator.ReliefLandHeight(px - reach.DirZ * side, pz + reach.DirX * side)
                   + TerrainGenerator.ReliefLandHeight(px + reach.DirZ * side, pz - reach.DirX * side);
            count += 2;
        }
        return sum / count;
    }

    // One reach with its rolled bends, read from the hash at `i` on
    private static LakeReach MakeReach(ulong hash, int i, float x, float z, float angle, float halfLength,
        float halfWidth, float waveShare)
    {
        var wave1 = waveShare * MathUtils.Lerp(BigWaterConfig.WindingLakeWave1Min, BigWaterConfig.WindingLakeWave1Max,
            SplitMix64.Unit(hash, i));
        var wave2 = waveShare * MathUtils.Lerp(BigWaterConfig.WindingLakeWave2Min, BigWaterConfig.WindingLakeWave2Max,
            SplitMix64.Unit(hash, i + 1));
        var amp1 = wave1 * MathUtils.Lerp(BigWaterConfig.WindingLakeBend1Min, BigWaterConfig.WindingLakeBend1Max,
            SplitMix64.Unit(hash, i + 2));
        var amp2 = wave2 * MathUtils.Lerp(BigWaterConfig.WindingLakeBend2Min, BigWaterConfig.WindingLakeBend2Max,
            SplitMix64.Unit(hash, i + 3));
        return new LakeReach(x, z, MathF.Cos(angle), MathF.Sin(angle), halfLength, halfWidth,
            MathF.Tau / wave1, amp1, SplitMix64.Unit(hash, i + 4) * MathF.Tau,
            MathF.Tau / wave2, amp2, SplitMix64.Unit(hash, i + 5) * MathF.Tau,
            SplitMix64.Unit(hash, i + 6) * 100000f);
    }

    // How far past its center line a reach changes the land: its widest water plus the flank
    private static float MarginOf(in LakeReach reach) =>
        reach.HalfWidth * WidthGrowth + BigWaterConfig.WindingLakeFlankReach;

    // Points along a reach's center line and past both ends to the round tips
    private static IEnumerable<(float X, float Z)> LinePoints(LakeReach reach, float shore)
    {
        var steps = (int)MathF.Ceiling(2f * (reach.HalfLength + shore) / BigWaterConfig.WindingLakeSampleSpacing);
        for (var s = 0; s <= steps; s++)
        {
            var u = -reach.HalfLength - shore + s * BigWaterConfig.WindingLakeSampleSpacing;
            var (px, pz) = reach.PointAt(Math.Clamp(u, -reach.HalfLength, reach.HalfLength));
            if (u < -reach.HalfLength || u > reach.HalfLength)
            {
                // Past an end: the round tip, straight on along the reach
                var over = MathF.Abs(u) - reach.HalfLength;
                px += MathF.CopySign(over, u) * reach.DirX;
                pz += MathF.CopySign(over, u) * reach.DirZ;
            }
            yield return (px, pz);
        }
    }

    // The climate along a reach's center line and along both of its widest shores holds water
    private static bool ClimateHolds(in LakeReach reach)
    {
        var shore = reach.HalfWidth * WidthGrowth;
        foreach (var (px, pz) in LinePoints(reach, shore))
            if (!HoldsWater(px, pz) || !HoldsWater(px - reach.DirZ * shore, pz + reach.DirX * shore)
                                    || !HoldsWater(px + reach.DirZ * shore, pz - reach.DirX * shore))
                return false;
        return true;
    }

    /// <summary>Whether the climate at (x, z) holds a lake's open water: no sea, desert or Charred land, nor, unless it may
    /// be <paramref name="frozen"/>, snow.</summary>
    internal static bool HoldsWater(float x, float z, bool frozen = false)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        if (biome is Biome.Desert or Biome.Charred or Biome.Ocean || ocean > 0f
            || desert > BigWaterConfig.WindingLakeMaxDesert)
            return false;
        // Open water: a lake whose shore climate already snows would freeze over and read as a snowfield
        if (!frozen && BiomeClassifier.ColdWeight(x, z) >= WorldGenerationConfig.SnowColdThreshold) return false;
        return BiomeClassifier.VolcanicProvince(x, z, ocean) < WorldGenerationConfig.VolcanicClassifyThreshold - 0.15f;
    }

    // Whether an accepted massif or lone peak comes within the water and flank of any reach. Reads the cached relief
    // verdicts one way: a relief site measures land without the winding lakes
    private static bool MeetsReliefSite(in WindingLakeSite site, float centerX, float centerZ, float reach) =>
        MeetsSiteOf(site, centerX, centerZ, WorldGenerationConfig.MassifCellBlocks,
            reach + WorldGenerationConfig.MassifMaxRadius, massif: true)
        || MeetsSiteOf(site, centerX, centerZ, WorldGenerationConfig.PeakCellBlocks,
            reach + WorldGenerationConfig.PeakMaxRadius, massif: false);

    private static bool MeetsSiteOf(in WindingLakeSite site, float centerX, float centerZ, int cellBlocks, float reach,
        bool massif)
    {
        TerrainSites.CellRange(centerX, cellBlocks, reach, out var minX, out var maxX);
        TerrainSites.CellRange(centerZ, cellBlocks, reach, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var relief = massif ? TerrainPeaks.MassifSiteAt(gx, gz) : TerrainPeaks.PeakSiteAt(gx, gz);
            if (!relief.Exists) continue;
            for (var k = 0; k < ReachCount; k++)
            {
                var r = site.ReachAt(k);
                if (r.Exists && r.Distance(relief.CenterX, relief.CenterZ, out _) < relief.Radius + MarginOf(r))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The land height <paramref name="land"/> at (x, z) with a winding lake pressed into it: under the water the bowl
    /// (or an islet's crest, which may lift the land), past it the flank, which only lowers land and never below a block
    /// over the sea level unless it already was. The exact identity in a Legacy world and outside every footprint.
    /// </summary>
    internal static float Carve(float x, float z, float land)
    {
        if (!Active || !TryNearest(x, z, out var site, out var edge, out var share)) return land;
        if (edge < 0f)
        {
            var target = FloorAt(site, x, z, share);
            return target >= WorldGenerationConfig.SeaLevel ? target : MathF.Min(land, target);
        }

        if (edge >= BigWaterConfig.WindingLakeFlankReach) return land;
        var flank = WorldGenerationConfig.SeaLevel + 1f
                    + edge * (BigWaterConfig.WindingLakeFlankSlope + BigWaterConfig.WindingLakeFlankCurve * edge);
        var bank = WorldGenerationConfig.SeaLevel + 1f;
        return MathF.Max(MathF.Min(land, flank), MathF.Min(land, bank));
    }

    /// <summary>
    /// The winding-lake water at (x, z): 1 where the column lies under a winding lake's water (it floods to the sea level),
    /// else 0. <paramref name="floor"/> is the floor the lake tier reports there (the sea level over the bowl, which the
    /// carve in <see cref="TerrainGenerator.Compute"/> then leaves alone, or an islet's crest), and
    /// <paramref name="guard"/> the ravine guard: 1 up to <see cref="BigWaterConfig.WindingLakeGuardBlocks"/> past the
    /// water, easing to 0 over as many again.
    /// </summary>
    internal static float Sample(float x, float z, out int floor, out float guard)
    {
        floor = 0;
        guard = 0f;
        if (!Active || !TryNearest(x, z, out var site, out var edge, out var share)) return 0f;
        guard = 1f - MathUtils.SmoothStep(BigWaterConfig.WindingLakeGuardBlocks, 2f * BigWaterConfig.WindingLakeGuardBlocks,
            edge);
        if (edge >= 0f) return 0f;
        var target = FloorAt(site, x, z, share);
        floor = Math.Max(WorldGenerationConfig.SeaLevel, (int)MathF.Floor(target));
        return 1f;
    }

    /// <summary>Whether an accepted winding lake's footprint (its water and flank) comes within
    /// <paramref name="margin"/> of (x, z): what a pond or a great lake asks so it yields to one.</summary>
    internal static bool NearFootprint(float x, float z, float margin)
    {
        if (!Active) return false;
        TerrainSites.CellRange(x, BigWaterConfig.WindingLakeCellBlocks, MaxReach + margin, out var minX, out var maxX);
        TerrainSites.CellRange(z, BigWaterConfig.WindingLakeCellBlocks, MaxReach + margin, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (!TryRoll(gx, gz, out _, out var centerX, out var centerZ, out var size)) continue;
            var cx = x - centerX;
            var cz = z - centerZ;
            var cull = NominalReach(size) + margin;
            if (cx * cx + cz * cz >= cull * cull) continue;
            var site = SiteAt(gx, gz);
            if (!site.Exists) continue;
            for (var k = 0; k < ReachCount; k++)
            {
                var r = site.ReachAt(k);
                if (r.Exists && r.Distance(x, z, out _) < r.HalfWidth * WidthGrowth + BigWaterConfig.WindingLakeFlankReach + margin)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The site reaching (x, z) and where the column lies against it: <paramref name="edge"/> the blocks past its nearest
    /// water's edge (negative inside the water) and <paramref name="share"/> the distance from that reach's center line
    /// over the water's half-width there (under 1 in the water). Where footprints overlap the site whose water is nearest
    /// wins, so the flank, a continuous function of that distance, stays continuous and either lake's water wins over the
    /// other's flank. False where no accepted site's footprint reaches.
    /// </summary>
    private static bool TryNearest(float x, float z, out WindingLakeSite site, out float edge, out float share)
    {
        site = default;
        edge = float.MaxValue;
        share = float.MaxValue;
        const float clear = BigWaterConfig.WindingLakeSpawnClear;
        if (x * x + z * z < clear * clear) return false;

        var found = false;
        TerrainSites.CellRange(x, BigWaterConfig.WindingLakeCellBlocks, MaxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, BigWaterConfig.WindingLakeCellBlocks, MaxReach, out var minZ, out var maxZ);
        var slots = t_slots ??= new SiteSlots<WindingLakeSite>(RollOf, SiteOf);
        var epoch = _epoch;
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            ref var slot = ref slots.At(gx, gz, epoch);
            var cx = x - slot.X;
            var cz = z - slot.Z;
            var d2 = cx * cx + cz * cz;
            if (d2 >= slot.Reach * slot.Reach) continue;
            ref readonly var candidate = ref slots.Judged(ref slot).Site;
            if (!candidate.Exists || d2 >= candidate.Reach * candidate.Reach) continue;
            if (!Locate(candidate, x, z, out var e, out var s) || e >= edge) continue;
            site = candidate;
            edge = e;
            share = s;
            found = true;
        }
        return found;
    }

    // The nearest water edge of any reach of the site, and the share of that reach's half-width; false past the flank
    private static bool Locate(in WindingLakeSite site, float x, float z, out float edge, out float share)
    {
        edge = float.MaxValue;
        share = float.MaxValue;
        var bayRead = false;
        var bay = 1f;
        for (var k = 0; k < ReachCount; k++)
        {
            var r = site.ReachAt(k);
            if (!r.Exists) continue;
            var d = r.Distance(x, z, out var u);
            if (d >= MarginOf(r)) continue;

            var w = 0f;
            var e = u / r.HalfLength;
            var e2 = e * e;
            if (e2 < 1f)
            {
                if (!bayRead)
                {
                    bay = 1f + BigWaterConfig.WindingLakeBayAmplitude * TerrainNoise.WindingLakeBayNoise.GetNoise(x, z);
                    bayRead = true;
                }
                var along = MathUtils.SmoothStep(-0.5f, 0.5f, TerrainNoise.WindingLakeWidthNoise.GetNoise(u, r.WidthRow));
                w = r.HalfWidth * MathUtils.Lerp(BigWaterConfig.WindingLakeWidthMin, BigWaterConfig.WindingLakeWidthMax, along)
                    * MathF.Sqrt(1f - e2 * e2) * bay;
            }

            var past = d - w;
            if (past >= edge) continue;
            edge = past;
            share = w > 0f ? d / w : float.MaxValue;
        }
        return edge < BigWaterConfig.WindingLakeFlankReach;
    }

    /// <summary>The ground under a winding lake's water at (x, z), <paramref name="share"/> of the way from its center line
    /// to its shore: the bowl, a block under the sea level at the shore and <see cref="WindingLakeSite.Depth"/> under it on
    /// the line, raised into an islet's crest over the water where the islet noise passes the site's threshold away from
    /// the shore.</summary>
    private static float FloorAt(in WindingLakeSite site, float x, float z, float share)
    {
        var bowl = MathF.Pow(MathF.Max(0f, 1f - share * share), 0.75f);
        var floor = WorldGenerationConfig.SeaLevel - 1f - (site.Depth - 1f) * bowl;
        var away = 1f - MathUtils.SmoothStep(0.5f, 0.82f, share);
        if (away <= 0f) return floor;
        var n = TerrainNoise.WindingLakeIsletNoise.GetNoise(x, z);
        var rise = MathUtils.SmoothStep(site.IsletThreshold, site.IsletThreshold + 0.14f, n) * away;
        if (rise <= 0f) return floor;
        var crest = WorldGenerationConfig.SeaLevel + 1.5f
                    + BigWaterConfig.WindingLakeIsletCrest * MathUtils.SmoothStep(site.IsletThreshold + 0.1f, 0.95f, n);
        return MathUtils.Lerp(floor, crest, rise);
    }
}
