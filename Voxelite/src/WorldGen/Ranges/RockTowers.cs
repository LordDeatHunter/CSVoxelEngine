using System;
using System.Threading;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// Rock towers (Dynamic worlds only): blocky rock that rises abruptly out of gentle land. In temperate and cold
/// climates a tower is a Dolomite massif: up to three squarish lobes, each a stack of tiers with near-vertical walls a
/// couple of blocks thick, a crenellated gray crown and a gravel apron at its foot, standing in open meadow. In warm,
/// wet climates it is a karst tower: a round limestone dome with sheer sides, a green ledge partway up and a green top.
/// Where a field stands is a low-frequency region noise; inside a field one candidate per
/// <see cref="RockTowerConfig.CellBlocks"/> cell rolls a tower, judged once (spawn clearing, no sea, desert, wetland or
/// Charred land at its center and rim, the kind from its center's climate) and cached. <see cref="Apply"/> raises the
/// forest profile by the tallest tower over a column and reports its bare faces; it is the exact identity off every
/// tower. Acceptance reads only climate, never a height, so nothing recurses through it. A pure function of position
/// and the seed, safe on any thread.
/// </summary>
internal static class RockTowers
{
    private static FastNoiseLite _regionNoise = null!;
    private static FastNoiseLite _wobbleNoise = null!;
    private static FastNoiseLite _crownNoise = null!;
    private static FastNoiseLite _gravelNoise = null!;

    private static readonly GenerationalCache<(int X, int Z), RockTowerSite?> Cache =
        new(RockTowerConfig.CacheCapacity, RockTowerConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), RockTowerSite?> BuildSiteFor = BuildSite;

    /// <summary>How far (blocks) a tower column can lie from its site's center: the farthest lobe's offset plus its
    /// radius widened by the apron, the square corner and the wobble, and a block of rounding; the larger of the kinds.</summary>
    internal static readonly float MaxReach = MathF.Max(
        LobeReach(RockTowerConfig.DolomiteMaxRadius * RockTowerConfig.DolomiteSpreadMax, RockTowerConfig.DolomiteMaxRadius),
        LobeReach(RockTowerConfig.KarstMaxRadius * RockTowerConfig.KarstSpreadMax, RockTowerConfig.KarstMaxRadius));

    private const float AspectMin = 0.6f;
    // How far a square (superellipse p = 4) outline's corner lies, in radii: 2^(1/4)
    private const float SquareCornerReach = 1.1892f;

    // The reach of a lobe offset by the given distance from its site's center
    private static float LobeReach(float offset, float radius) =>
        offset + radius * (1f + RockTowerConfig.ApronWidth) * SquareCornerReach
        / (1f - RockTowerConfig.WobbleAmplitude) + 1f;

    static RockTowers() => Reseed();

    /// <summary>Builds the noise channels from the current seed; <see cref="WorldSeed.Apply"/> runs it between worlds.</summary>
    internal static void Reseed()
    {
        _regionNoise = TerrainNoise.MakeNoise(RockTowerConfig.RegionSeedOffset, RockTowerConfig.RegionFrequency);
        _wobbleNoise = TerrainNoise.MakeNoise(RockTowerConfig.WobbleSeedOffset, RockTowerConfig.WobbleFrequency, octaves: 2);
        _crownNoise = TerrainNoise.MakeNoise(RockTowerConfig.CrownSeedOffset, RockTowerConfig.CrownFrequency);
        _gravelNoise = TerrainNoise.MakeNoise(RockTowerConfig.GravelSeedOffset, RockTowerConfig.GravelFrequency);
    }

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        Cache.Clear();
        Interlocked.Increment(ref _epoch);
    }

    // A thread's last window of WindowCells x WindowCells verdicts: neighboring columns read the same few cells, so
    // most columns skip the shared cache. Stamped with the cache epoch, so a reset invalidates every thread's window.
    private const int WindowCells = 4;
    private static int _epoch;
    [ThreadStatic] private static RockTowerSite?[]? _window;
    [ThreadStatic] private static int _windowX;
    [ThreadStatic] private static int _windowZ;
    [ThreadStatic] private static int _windowEpoch;

    // The verdicts of cells minX..minX+span, minZ..minZ+span through the thread's window (span < WindowCells)
    private static RockTowerSite?[] Window(int minX, int minZ, int maxX, int maxZ)
    {
        var window = _window ??= new RockTowerSite?[WindowCells * WindowCells];
        var epoch = Volatile.Read(ref _epoch);
        if (_windowEpoch == epoch && minX >= _windowX && minZ >= _windowZ
            && maxX < _windowX + WindowCells && maxZ < _windowZ + WindowCells)
            return window;
        _windowX = minX;
        _windowZ = minZ;
        _windowEpoch = epoch;
        for (var i = 0; i < WindowCells; i++)
        for (var j = 0; j < WindowCells; j++)
            window[i * WindowCells + j] = SiteAt(minX + i, minZ + j);
        return window;
    }

    /// <summary>The cached verdict of cell (gx, gz): its tower, or null.</summary>
    internal static RockTowerSite? SiteAt(int gx, int gz) => Cache.GetOrAdd((gx, gz), BuildSiteFor);

    /// <summary>
    /// <paramref name="land"/> raised by the tallest tower over (x, z), and whether the column is bare rock (a
    /// wall, a Dolomite crown or the inner apron). Returns <paramref name="land"/> itself and false wherever no tower
    /// reaches, so land off every tower keeps its bits.
    /// </summary>
    internal static float Apply(float x, float z, float land, out bool bare)
    {
        var rise = Sample(x, z, out bare, out _);
        return rise > 0f ? land + rise : land;
    }

    /// <summary>
    /// Whether the bare column (x, z) is a Dolomite apron's scree: inside the apron's inner share and on a gravel
    /// patch. The chunk fill still asks for gentle ground, so a wall stays rock.
    /// </summary>
    internal static bool IsApronScree(float x, float z)
    {
        Sample(x, z, out _, out var scree);
        return scree && _gravelNoise.GetNoise(x, z) > RockTowerConfig.GravelThreshold;
    }

    /// <summary>The kind of the tallest tower over (x, z), or null where none reaches: the cliff strata band its
    /// faces with the tower's own rock.</summary>
    internal static RockTowerKind? KindAt(float x, float z)
    {
        Sample(x, z, out _, out _, out var kind);
        return kind;
    }

    /// <summary>
    /// The tree gate's hook (<see cref="TreeGenerator"/>): whether a tree candidate at (x, z) gives way to a tower. A
    /// tower stands in open ground, so within <see cref="RockTowerConfig.MeadowBlocks"/> of a footprint's outline only
    /// the share <see cref="RockTowerConfig.MeadowTreeKeep"/> of the candidates (by their 0..1
    /// <paramref name="relativeHash"/>) survive, and none on a wall or the apron; a tower's top and ledges keep theirs.
    /// </summary>
    internal static bool ClearsTree(int x, int z, float relativeHash)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || RockTowerConfig.Enabled <= 0f) return false;
        if (_regionNoise.GetNoise(x, z) < RockTowerConfig.RegionStart - RockTowerConfig.RegionColumnMargin) return false;
        if (Sample(x, z, out var bare, out _) > 0f) return bare;
        if (relativeHash < RockTowerConfig.MeadowTreeKeep) return false;

        const float meadow = RockTowerConfig.MeadowBlocks;
        TerrainSites.CellRange(x, RockTowerConfig.CellBlocks, MaxReach + meadow, out var minX, out var maxX);
        TerrainSites.CellRange(z, RockTowerConfig.CellBlocks, MaxReach + meadow, out var minZ, out var maxZ);
        var window = Window(minX, minZ, maxX, maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            if (Within(window[(gx - _windowX) * WindowCells + gz - _windowZ], x, z, meadow)) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a tower's footprint outline runs within <paramref name="distance"/> of (x, z): the gate that keeps another
    /// land form (a lifted block) from standing on or against a tower. Reads only the cell verdicts, which read the
    /// climate and never a height, so a height term's verdict may ask it. False in a Legacy world and with the switch off.
    /// </summary>
    internal static bool IsNear(float x, float z, float distance)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || RockTowerConfig.Enabled <= 0f) return false;
        TerrainSites.CellRange(x, RockTowerConfig.CellBlocks, MaxReach + distance, out var minX, out var maxX);
        TerrainSites.CellRange(z, RockTowerConfig.CellBlocks, MaxReach + distance, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
            if (Within(SiteAt(gx, gz), x, z, distance)) return true;
        return false;
    }

    // Whether the site's footprint outline (any of its lobes) runs within distance of (x, z)
    private static bool Within(RockTowerSite? site, float x, float z, float distance)
    {
        if (site is null) return false;
        var dx = x - site.CenterX;
        var dz = z - site.CenterZ;
        var cull = site.Reach + distance;
        if (dx * dx + dz * dz > cull * cull) return false;
        foreach (var lobe in site.Lobes)
            if ((lobe.Distance(x, z) - 1f) * lobe.Radius < distance) return true;
        return false;
    }

    /// <summary>0..1 share of the funky terrain a column keeps: none on a tower, whose walls it would shred.</summary>
    internal static float FunkShare(float x, float z) => Sample(x, z, out _, out _) > 0f ? 0f : 1f;

    /// <summary>
    /// The rise of the tallest tower over (x, z) (0 where none reaches), whether that column is bare rock and
    /// whether it lies on the inner apron. Cheapest first: a Legacy world, the switch, then the region noise with
    /// its margin, then the cell verdicts culled by their reach.
    /// </summary>
    internal static float Sample(float x, float z, out bool bare, out bool scree) => Sample(x, z, out bare, out scree, out _);

    private static float Sample(float x, float z, out bool bare, out bool scree, out RockTowerKind? kind)
    {
        bare = false;
        scree = false;
        kind = null;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || RockTowerConfig.Enabled <= 0f) return 0f;
        if (_regionNoise.GetNoise(x, z) < RockTowerConfig.RegionStart - RockTowerConfig.RegionColumnMargin) return 0f;

        TerrainSites.CellRange(x, RockTowerConfig.CellBlocks, MaxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, RockTowerConfig.CellBlocks, MaxReach, out var minZ, out var maxZ);
        var best = 0f;
        var wobble = float.NaN;
        var crown = float.NaN;
        var window = Window(minX, minZ, maxX, maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = window[(gx - _windowX) * WindowCells + gz - _windowZ];
            if (site is null) continue;
            var dx = x - site.CenterX;
            var dz = z - site.CenterZ;
            if (dx * dx + dz * dz > site.Reach * site.Reach) continue;
            var outline = site.Kind == RockTowerKind.Dolomite ? 1f + RockTowerConfig.ApronWidth : 1f;
            foreach (var lobe in site.Lobes)
            {
                // Past the outline even at the widest wobble: nothing here, and no noise read
                var plain = lobe.Distance(x, z);
                if (plain * (1f - RockTowerConfig.WobbleAmplitude) >= outline) continue;
                if (float.IsNaN(wobble))
                {
                    wobble = 1f + RockTowerConfig.WobbleAmplitude * _wobbleNoise.GetNoise(x, z);
                    crown = CrownAt(x, z);
                }
                var d = plain * wobble;
                var rise = lobe.Rise(site.Kind, d, crown, out var tier);
                if (rise <= best) continue;
                best = rise;
                kind = site.Kind;
                scree = tier == -2 && d - 1f < RockTowerConfig.ApronWidth * RockTowerConfig.ApronScreeShare;
                // The slope along the lobe's radius, one and a half blocks out; a wall's whole climb is
                // across a couple of blocks, so it reads far steeper than any ledge or top
                const float probe = 1.5f;
                var outer = lobe.Rise(site.Kind, d + probe / lobe.Radius, crown, out _);
                var steep = MathF.Abs(rise - outer) / probe > RockTowerConfig.GreenMaxSlope;
                var crownTop = site.Kind == RockTowerKind.Dolomite && tier == lobe.TierShare.Length - 1;
                bare = steep || crownTop || scree;
            }
        }
        return best;
    }

    // The Dolomite crown's share of its top tier at (x, z): flat levels from 1 - CrownJag to 1
    private static float CrownAt(float x, float z)
    {
        var n = MathF.Abs(_crownNoise.GetNoise(x, z));
        const int levels = RockTowerConfig.CrownLevels;
        var q = MathF.Min(MathF.Floor(n * levels * 1.4f), levels - 1) / (levels - 1);
        return 1f - RockTowerConfig.CrownJag + RockTowerConfig.CrownJag * q;
    }

    private static RockTowerSite? BuildSite((int X, int Z) cell)
    {
        TerrainSites.TryRoll(cell.X, cell.Z, RockTowerConfig.CellBlocks, RockTowerConfig.Salt, 1f, 1f,
            out var hash, out var cx, out var cz, out var size);
        // Wholly past the spawn clearing
        if (MathF.Sqrt(cx * cx + cz * cz) - MaxReach < WorldGenerationConfig.DynamicReliefSpawnClearEnd) return null;
        var strength = MathUtils.SmoothStep(RockTowerConfig.RegionStart, RockTowerConfig.RegionEnd,
            _regionNoise.GetNoise(cx, cz));
        if (strength <= 0f) return null;

        // A tower rises out of lowland or a low upland; on a high plateau, a cordillera or a range the ceiling would
        // squash it
        var highland = TerrainRelief.HighlandWeight(cx, cz);
        if (highland > RockTowerConfig.MaxHighland) return null;
        if (TerrainRelief.CordilleraSupport(cx, cz) > RockTowerConfig.MaxCordillera) return null;
        if (ExtremeRanges.Profile(cx, cz, BiomeClassifier.PreIslandOceanWeight(cx, cz)) > 0f) return null;
        BiomeClassifier.SampleClimate(cx, cz, out var temperature, out var humidity);
        var karst = BiomeClassifier.JungleOf(temperature, humidity) >= RockTowerConfig.KarstMinJungle
                    || (BiomeClassifier.WarmOf(temperature) >= RockTowerConfig.KarstMinWarm
                        && BiomeClassifier.WetnessOf(humidity) >= RockTowerConfig.KarstMinWetness);
        if (karst && highland > RockTowerConfig.KarstMaxHighland) return null;
        var chance = karst ? RockTowerConfig.KarstChance : RockTowerConfig.DolomiteChance;
        if (SplitMix64.Unit(hash, 4) >= chance * strength) return null;

        var kind = karst ? RockTowerKind.Karst : RockTowerKind.Dolomite;
        var radius = karst
            ? MathUtils.Lerp(RockTowerConfig.KarstMinRadius, RockTowerConfig.KarstMaxRadius, size)
            : MathUtils.Lerp(RockTowerConfig.DolomiteMinRadius, RockTowerConfig.DolomiteMaxRadius, size);
        var heightScale = MathUtils.Lerp(RockTowerConfig.EdgeHeightShare, 1f, strength);
        var lobeCount = 1 + (int)(SplitMix64.Unit(hash, 5)
            * (karst ? RockTowerConfig.KarstMaxLobes : RockTowerConfig.DolomiteMaxLobes));
        var lobes = new TowerLobe[lobeCount];
        var reach = 0f;
        var heading = SplitMix64.Unit(hash, 6) * MathF.Tau;
        for (var k = 0; k < lobeCount; k++)
        {
            var b = 10 + k * 12;
            var lobeRadius = radius;
            var lx = cx;
            var lz = cz;
            if (k > 0)
            {
                // A Dolomite's lobes overlap into one massif; a karst cluster's towers stand apart round the first
                lobeRadius *= MathUtils.Lerp(karst ? 0.7f : 0.45f, karst ? 1f : 0.8f, SplitMix64.Unit(hash, b));
                var angle = karst
                    ? heading + k * MathF.Tau / lobeCount + 0.6f * (SplitMix64.Unit(hash, b + 1) - 0.5f)
                    : heading + k * MathF.PI * MathUtils.Lerp(0.5f, 1.1f, SplitMix64.Unit(hash, b + 1));
                var offset = radius * (karst
                    ? MathUtils.Lerp(RockTowerConfig.KarstSpreadMin, RockTowerConfig.KarstSpreadMax, SplitMix64.Unit(hash, b + 2))
                    : MathUtils.Lerp(RockTowerConfig.DolomiteSpreadMin, RockTowerConfig.DolomiteSpreadMax,
                        SplitMix64.Unit(hash, b + 2)));
                lx += MathF.Cos(angle) * offset;
                lz += MathF.Sin(angle) * offset;
            }
            var turn = SplitMix64.Unit(hash, b + 3) * MathF.PI;
            var aspect = MathUtils.Lerp(AspectMin, 1f, SplitMix64.Unit(hash, b + 4));
            var lobeScale = heightScale * (k == 0 ? 1f : MathUtils.Lerp(0.7f, 1.15f, SplitMix64.Unit(hash, b + 5)));
            var (shares, heights) = karst ? KarstTiers(hash, b, lobeScale) : DolomiteTiers(hash, b, lobeScale);
            lobes[k] = new TowerLobe(lx, lz, lobeRadius, MathF.Cos(turn), MathF.Sin(turn), aspect,
                karst ? RockTowerConfig.KarstSquareness : RockTowerConfig.DolomiteSquareness, shares, heights);
            var lobeReach = LobeReach(MathF.Sqrt((lx - cx) * (lx - cx) + (lz - cz) * (lz - cz)), lobeRadius);
            reach = MathF.Max(reach, lobeReach);
        }

        // No sea, desert, wetland or scorched land under the tower or round its rim: their lerps would dilute the walls
        if (!IsFirmLand(cx, cz)) return null;
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(cx, cz, reach, k, out var rx, out var rz);
            if (!IsFirmLand(rx, rz)) return null;
        }
        return new RockTowerSite(kind, cx, cz, reach, lobes);
    }

    // Whether (x, z) is land a tower may stand on: no ocean, desert or wetland weight and not Charred
    private static bool IsFirmLand(float x, float z)
    {
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
        if (ocean > 0f || desert > 0f || biome == Biome.Charred) return false;
        return BiomeClassifier.WetlandWeight(x, z, ocean) <= 0f;
    }

    // A Dolomite lobe's tiers: a tall base, a narrower upper tier and, by chance, a narrow summit tower
    private static (float[] Shares, float[] Heights) DolomiteTiers(ulong hash, int b, float scale)
    {
        var baseHeight = MathUtils.Lerp(RockTowerConfig.DolomiteBaseMinHeight, RockTowerConfig.DolomiteBaseMaxHeight,
            SplitMix64.Unit(hash, b + 6)) * scale;
        var upperShare = MathUtils.Lerp(RockTowerConfig.DolomiteUpperMinShare, RockTowerConfig.DolomiteUpperMaxShare,
            SplitMix64.Unit(hash, b + 7));
        var upperHeight = MathUtils.Lerp(RockTowerConfig.DolomiteUpperMinHeight, RockTowerConfig.DolomiteUpperMaxHeight,
            SplitMix64.Unit(hash, b + 8)) * scale;
        if (SplitMix64.Unit(hash, b + 9) >= RockTowerConfig.DolomiteSpireChance)
            return ([1f, upperShare], [baseHeight, upperHeight]);
        var spireShare = upperShare * MathUtils.Lerp(0.35f, 0.6f, SplitMix64.Unit(hash, b + 10));
        return ([1f, upperShare, spireShare], [baseHeight, upperHeight, upperHeight * 0.8f]);
    }

    // A karst lobe's tiers: a sheer base up to a green ledge, then the domed upper tower
    private static (float[] Shares, float[] Heights) KarstTiers(ulong hash, int b, float scale)
    {
        var height = MathUtils.Lerp(RockTowerConfig.KarstMinHeight, RockTowerConfig.KarstMaxHeight,
            SplitMix64.Unit(hash, b + 6)) * scale;
        var ledge = MathUtils.Lerp(RockTowerConfig.KarstLedgeMinShare, RockTowerConfig.KarstLedgeMaxShare,
            SplitMix64.Unit(hash, b + 7));
        var upper = height * RockTowerConfig.KarstUpperHeightShare;
        return ([1f, ledge], [height - upper, upper]);
    }
}
