using System;
using System.Threading;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// What the wild massifs do to one column (<see cref="WildMassifs.Sample"/>): the absolute height the massif lifts the
/// land toward, how much of that lift the column takes (1 in the massif's body, easing to 0 at its foot) and whether
/// the column is bare rock. The default is the identity.
/// </summary>
internal readonly struct WildColumn(float target, float fade, bool bare, bool digs = false)
{
    /// <summary>The absolute height the massif's surface stands at over this column.</summary>
    internal readonly float Target = target;

    /// <summary>0..1 share of the lift the column takes.</summary>
    internal readonly float Fade = fade;

    /// <summary>Whether the column is a steep face or a terrace riser, which shows rock instead of the biome's ground.</summary>
    internal readonly bool Bare = bare;

    /// <summary>Whether the column is a tarn's bowl, which the massif digs to even where the land stands higher.</summary>
    internal readonly bool Digs = digs;

    /// <summary><paramref name="land"/> lifted toward the massif's surface: never lowered except into a tarn's bowl,
    /// and <paramref name="land"/> itself, bit for bit, where the fade is 0 or the land already stands higher.</summary>
    internal float Apply(float land)
    {
        if (Fade <= 0f) return land;
        if (Target > land) return land + (Target - land) * Fade;
        return Digs ? Target : land;
    }
}

/// <summary>
/// Wild massifs (Dynamic worlds only): rare landmark mountains of one to three horn peaks, in any land biome. Each horn
/// is a concave flank <c>H (1 - r)^p</c> that sweeps up from a shallow foot into a sharp tip, its footprint lobed into
/// aretes and gullies and warped ragged; neighboring horns overlap into a notched saddle, which on most multi-horn
/// massifs holds a tarn behind a moraine lip. The foothills are terraced, the upper faces cragged by a ridged noise,
/// and steep faces and terrace risers are bare rock (the cliff strata band them, the snow rules cap them and the
/// steepest shed their snow in patches). One candidate per <see cref="WildMassifConfig.CellBlocks"/> cell; a cell's
/// verdict (cached) refuses the spawn clearing, a nearer neighbor, any sea, wetland or Charred land under it, an
/// extreme range and a rock tower, and reads the land only through <see cref="TerrainGenerator.WildFreeLandHeight"/>,
/// which leaves this term out, so nothing recurses through it. Features that must keep off a massif (lifted land,
/// lone peaks, lakes, arches, spires, volcanoes) ask <see cref="IsNear"/>, which reads only the verdicts. A pure
/// function of position and the seed, safe on any thread.
/// </summary>
internal static class WildMassifs
{
    private static FastNoiseLite _warpNoise = null!;
    private static FastNoiseLite _roughNoise = null!;

    private static readonly GenerationalCache<(int X, int Z), WildMassifSite?> Cache =
        new(WildMassifConfig.CacheCapacity, WildMassifConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), WildMassifSite?> BuildSiteFor = BuildSite;

    // The widest horn footprint: the tallest horn at the broadest radius
    private const float MaxRadius = WildMassifConfig.MaxHeight * WildMassifConfig.RadiusPerHeightMax;

    /// <summary>How far (blocks) a massif's column can lie from its center: a horn one spacing out, plus its lobed
    /// radius, the warp and a block of rounding.</summary>
    internal const float MaxReach = MaxRadius * WildMassifConfig.SpacingMax
                                    + MaxRadius * (1f + WildMassifConfig.Lobing) + WildMassifConfig.WarpBlocks + 1f;

    private static bool Enabled => WorldSeed.Profile == WorldGenProfile.Dynamic && WildMassifConfig.Enabled > 0f;

    static WildMassifs() => Reseed();

    /// <summary>Builds the noise channels from the current seed; <see cref="WorldSeed.Apply"/> runs it between worlds.</summary>
    internal static void Reseed()
    {
        _warpNoise = TerrainNoise.MakeNoise(WildMassifConfig.WarpSeedOffset, WildMassifConfig.WarpFrequency, octaves: 2);
        _roughNoise = TerrainNoise.MakeNoise(WildMassifConfig.RoughSeedOffset, WildMassifConfig.RoughFrequency, octaves: 2);
    }

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        Cache.Clear();
        Interlocked.Increment(ref _epoch);
    }

    // A thread's last window of WindowCells x WindowCells verdicts, stamped with the cache epoch (see RockTowers)
    private const int WindowCells = 3;
    private static int _epoch;
    [ThreadStatic] private static WildMassifSite?[]? _window;
    [ThreadStatic] private static int _windowX;
    [ThreadStatic] private static int _windowZ;
    [ThreadStatic] private static int _windowEpoch;

    private static WildMassifSite?[] Window(int minX, int minZ, int maxX, int maxZ)
    {
        var window = _window ??= new WildMassifSite?[WindowCells * WindowCells];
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

    /// <summary>The cached verdict of cell (gx, gz): its massif, or null.</summary>
    internal static WildMassifSite? SiteAt(int gx, int gz) => Cache.GetOrAdd((gx, gz), BuildSiteFor);

    /// <summary>The massif whose reach holds (x, z), or null. Accepted massifs never overlap (a candidate yields to
    /// any neighbor within two reaches), so at most one does.</summary>
    internal static WildMassifSite? SiteOver(float x, float z)
    {
        if (!Enabled) return null;
        TerrainSites.CellRange(x, WildMassifConfig.CellBlocks, MaxReach, out var minX, out var maxX);
        TerrainSites.CellRange(z, WildMassifConfig.CellBlocks, MaxReach, out var minZ, out var maxZ);
        var window = Window(minX, minZ, maxX, maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = window[(gx - _windowX) * WindowCells + gz - _windowZ];
            if (site is null) continue;
            var dx = x - site.CenterX;
            var dz = z - site.CenterZ;
            if (dx * dx + dz * dz <= site.Reach * site.Reach) return site;
        }
        return null;
    }

    /// <summary>The massif's effect on column (x, z); the identity (default) off every massif and in a Legacy world.</summary>
    internal static WildColumn Sample(float x, float z)
    {
        var site = SiteOver(x, z);
        return site is null ? default : Evaluate(site, x, z, out _, out _);
    }

    /// <summary>
    /// Whether a massif's tarn shapes column (x, z) (its water, lip or the start of its dam), the tarn's
    /// <paramref name="surface"/> and whether the column lies under the water (<paramref name="water"/>). The column
    /// fill floods the water columns to the surface and keeps ravines and canyons out of the whole guard.
    /// </summary>
    internal static bool TarnAt(float x, float z, out int surface, out bool water)
    {
        surface = 0;
        water = false;
        var site = SiteOver(x, z);
        if (site?.Tarn is not { } tarn) return false;
        var past = tarn.PastShore(x, z);
        if (past >= WildMassifConfig.RimWidth + 2f) return false;
        surface = tarn.Surface;
        water = past < 0f;
        return true;
    }

    /// <summary>The snow stamp's hook: whether a steep upper face at (x, z) sheds its snow, in patches, so rock shows
    /// through the snow like on a real horn.</summary>
    internal static bool ShedsSnow(float x, float z)
    {
        var site = SiteOver(x, z);
        if (site is null) return false;
        Evaluate(site, x, z, out var slope, out var rough);
        return slope > WildMassifConfig.SnowShedSlope && rough > WildMassifConfig.SnowShedThreshold;
    }

    /// <summary>The tree gate's hook: no trunk stands on a massif's bare faces or risers.</summary>
    internal static bool ClearsTree(float x, float z) => Sample(x, z).Bare;

    /// <summary>0..1 share of the funky terrain a column keeps: none on a massif, whose faces it would shred.</summary>
    internal static float FunkShare(float x, float z) => Sample(x, z).Fade > 0f ? 0f : 1f;

    /// <summary>
    /// Whether a massif's reach runs within <paramref name="distance"/> of (x, z): the gate that keeps another land
    /// form or a lake off a massif. Reads only the verdicts, which never read a height with this term in it, so any
    /// height term's or lake's verdict may ask it. False in a Legacy world and with the switch off.
    /// </summary>
    internal static bool IsNear(float x, float z, float distance)
    {
        if (!Enabled) return false;
        TerrainSites.CellRange(x, WildMassifConfig.CellBlocks, MaxReach + distance, out var minX, out var maxX);
        TerrainSites.CellRange(z, WildMassifConfig.CellBlocks, MaxReach + distance, out var minZ, out var maxZ);
        for (var gx = minX; gx <= maxX; gx++)
        for (var gz = minZ; gz <= maxZ; gz++)
        {
            var site = SiteAt(gx, gz);
            if (site is null) continue;
            var dx = x - site.CenterX;
            var dz = z - site.CenterZ;
            var cull = site.Reach + distance;
            if (dx * dx + dz * dz < cull * cull) return true;
        }
        return false;
    }

    // The massif's column at (x, z): the horns, the crags, the terraced foothills and the tarn; slope and rough are the
    // dominant horn's analytic slope and the 0..1 crag noise, for the snow shedding
    private static WildColumn Evaluate(WildMassifSite site, float x, float z, out float slope, out float rough)
    {
        var rise = HornRise(site.Horns, site.Horns[0].Height, x, z, out var nearest, out slope, out rough, out var riser);
        var fade = 1f - MathUtils.SmoothStep(WildMassifConfig.FadeStart, 1f, nearest);
        var target = site.BaseHeight + rise;
        var bare = riser || slope > WildMassifConfig.BareSlope;
        if (site.Tarn is not { } tarn) return new WildColumn(target, fade, bare);

        var past = tarn.PastShore(x, z);
        if (past >= site.TarnReach) return new WildColumn(target, fade, bare);
        // The verdict proved the water and its lip lie in the massif's body, where the fade is already 1
        if (past < 0f)
        {
            // The bowl: a block of water at the shore, deepening toward the middle
            var depth = MathUtils.SmoothStep(0f, 1f, -past / (tarn.Radius * 0.6f));
            var bowl = tarn.Surface - 1f - (WildMassifConfig.TarnDepth - 1f) * depth;
            return new WildColumn(MathF.Min(target, bowl), 1f, false, digs: true);
        }
        // The moraine: a lip over the water all round, then a dam falling away outside it, only ever raising the ground
        // and fading into the land with the massif past the lip
        var dam = tarn.Surface + WildMassifConfig.RimHeight
                  - MathF.Max(0f, past - WildMassifConfig.RimWidth) * WildMassifConfig.DamSlope;
        return dam > target ? new WildColumn(dam, fade, false) : new WildColumn(target, fade, bare);
    }

    // The horns' rise over the base at (x, z), crags and terraces included, and the nearest horn's normalized distance
    private static float HornRise(MassifHorn[] horns, float mainHeight, float x, float z, out float nearest,
        out float slope, out float rough, out bool riser)
    {
        var wx = x + WildMassifConfig.WarpBlocks * _warpNoise.GetNoise(x, z);
        var wz = z + WildMassifConfig.WarpBlocks * _warpNoise.GetNoise(x + 5003f, z - 5003f);
        nearest = float.MaxValue;
        slope = 0f;
        var rise = 0f;
        foreach (var horn in horns)
        {
            var r = horn.Distance(wx, wz);
            if (r < nearest) nearest = r;
            var h = horn.Rise(r);
            if (h <= rise) continue;
            rise = h;
            slope = horn.Slope(r);
        }

        // Crags: a ridged noise roughens the faces, faded in from the foot so the land meets the massif smoothly
        rough = 1f - MathF.Abs(_roughNoise.GetNoise(x, z));
        rise += WildMassifConfig.RoughBlocks * (2f * rough - 1f)
                * MathUtils.SmoothStep(0f, WildMassifConfig.RoughFadeRise, rise);
        rise = MathF.Max(0f, rise);

        // Terraced foothills: the stair below the terrace top, eased out over its top third
        riser = false;
        var top = WildMassifConfig.TerraceTopShare * mainHeight;
        if (rise >= top) return rise;
        var share = 1f - MathUtils.SmoothStep(top * 0.66f, top, rise);
        var stepped = MathUtils.Terrace(rise, WildMassifConfig.TerraceStep, WildMassifConfig.TerraceRiserStart);
        var scaled = rise / WildMassifConfig.TerraceStep;
        riser = share > 0.5f && scaled - MathF.Floor(scaled) > WildMassifConfig.TerraceRiserStart && rise > 1f;
        return MathUtils.Lerp(rise, stepped, share);
    }

    private static WildMassifSite? BuildSite((int X, int Z) cell)
    {
        if (!Enabled) return null;
        const int cellBlocks = WildMassifConfig.CellBlocks;
        if (!TerrainSites.TryRoll(cell.X, cell.Z, cellBlocks, WildMassifConfig.Salt, WildMassifConfig.Chance, 1f,
                out var hash, out var cx, out var cz, out var size))
            return null;
        if (MathF.Sqrt(cx * cx + cz * cz) - MaxReach < WorldGenerationConfig.DynamicReliefSpawnClearEnd) return null;
        // Never two massifs within each other's reach: the one with the lower roll yields
        if (TerrainSites.YieldsToNeighbor(cell.X, cell.Z, hash, cx, cz, 2f * MaxReach, cellBlocks,
                WildMassifConfig.Salt, WildMassifConfig.Chance, 1f))
            return null;

        // The horns' layout at their rolled height; the ceiling clamp below only shrinks it
        var count = SplitMix64.Unit(hash, 4) switch
        {
            < WildMassifConfig.OnePeakShare => 1,
            < WildMassifConfig.TwoPeakShare => 2,
            _ => 3,
        };
        var mainHeight = MathUtils.Lerp(WildMassifConfig.MinHeight, WildMassifConfig.MaxHeight, size);
        var heights = new float[count];
        for (var k = 0; k < count; k++)
            heights[k] = k == 0 ? mainHeight : mainHeight * MathUtils.Lerp(WildMassifConfig.SecondaryMinShare,
                WildMassifConfig.SecondaryMaxShare, SplitMix64.Unit(hash, 5 + k));
        var horns = Layout(hash, cx, cz, heights, 1f);
        var reach = ReachOf(horns, cx, cz);

        // Land all round: no sea, wetland, Charred land or extreme range under it, and clear of every rock tower
        if (!HoldsMassif(cx, cz)) return null;
        for (var ring = 1; ring <= 2; ring++)
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(cx, cz, reach * ring / 2f, k, out var rx, out var rz);
            if (!HoldsMassif(rx, rz)) return null;
        }
        if (RockTowers.IsNear(cx, cz, reach + WildMassifConfig.TowerGap)) return null;

        // The base: the mean land round the inner flanks, measured without any massif
        var baseHeight = TerrainGenerator.WildFreeLandHeight(cx, cz);
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(cx, cz, reach * 0.35f, k, out var rx, out var rz);
            baseHeight += TerrainGenerator.WildFreeLandHeight(rx, rz);
        }
        baseHeight /= TerrainSites.RimPoints + 1;

        // Every tip stays under the Dynamic ceiling, crags included; a massif squashed too flat is refused
        var room = WorldGenerationConfig.DynamicReliefCeilingHeight - WildMassifConfig.CeilingMargin
                   - WildMassifConfig.RoughBlocks - baseHeight;
        var scale = MathF.Min(1f, room / mainHeight);
        if (mainHeight * scale < WildMassifConfig.MinClampedHeight) return null;
        if (scale < 1f)
        {
            horns = Layout(hash, cx, cz, heights, scale);
            reach = ReachOf(horns, cx, cz);
        }

        var tarn = count >= 2 ? TryTarn(hash, horns, baseHeight) : null;
        var tarnReach = tarn is { } t ? t.Reach(baseHeight) : 0f;
        return new WildMassifSite(cx, cz, reach, baseHeight, horns, tarn, tarnReach);
    }

    // The horns of a massif: the main one at the center, each next one a spacing on from the main horn, the second
    // along the heading and the third bent off the far side, so a chain reads as a crest with notches
    private static MassifHorn[] Layout(ulong hash, float cx, float cz, float[] heights, float scale)
    {
        var horns = new MassifHorn[heights.Length];
        var heading = SplitMix64.Unit(hash, 9) * MathF.Tau;
        for (var k = 0; k < heights.Length; k++)
        {
            var b = 10 + k * 10;
            var height = heights[k] * scale;
            var radius = height * MathUtils.Lerp(WildMassifConfig.RadiusPerHeightMin,
                WildMassifConfig.RadiusPerHeightMax, SplitMix64.Unit(hash, b));
            var exponent = MathUtils.Lerp(WildMassifConfig.ProfileExponentMin, WildMassifConfig.ProfileExponentMax,
                SplitMix64.Unit(hash, b + 1));
            var x = cx;
            var z = cz;
            if (k > 0)
            {
                var angle = k == 1
                    ? heading
                    : heading + MathF.PI + MathUtils.Lerp(-0.9f, 0.9f, SplitMix64.Unit(hash, b + 2));
                var spacing = 0.5f * (horns[0].Radius + radius) * MathUtils.Lerp(WildMassifConfig.SpacingMin,
                    WildMassifConfig.SpacingMax, SplitMix64.Unit(hash, b + 3));
                x += MathF.Cos(angle) * spacing;
                z += MathF.Sin(angle) * spacing;
            }
            horns[k] = new MassifHorn(x, z, height, radius, exponent,
                new LobedOutline(hash, b + 4, WildMassifConfig.Lobing));
        }
        return horns;
    }

    private static float ReachOf(MassifHorn[] horns, float cx, float cz)
    {
        var reach = 0f;
        foreach (var horn in horns)
        {
            var dx = horn.X - cx;
            var dz = horn.Z - cz;
            reach = MathF.Max(reach, MathF.Sqrt(dx * dx + dz * dz)
                                     + horn.Radius * (1f + WildMassifConfig.Lobing) + WildMassifConfig.WarpBlocks + 1f);
        }
        return reach;
    }

    // Whether a massif may cover (x, z): land off the sea, a wetland, the Charred province and an extreme range
    private static bool HoldsMassif(float x, float z)
    {
        var preOcean = BiomeClassifier.PreIslandOceanWeight(x, z);
        if (preOcean > 0f) return false;
        var biome = BiomeClassifier.BiomeWeights(x, z, out var ocean, out _);
        if (ocean > 0f || biome == Biome.Charred) return false;
        if (BiomeClassifier.WetlandWeight(x, z, ocean) > 0f) return false;
        return ExtremeRanges.Profile(x, z, preOcean) <= 0f;
    }

    // The tarn in the saddle between the first two horns, or null: the lowest point of the crest between their tips,
    // where the ground may hold water (no desert, no river valley), wholly inside the massif's body so its lip and
    // dam are never faded into the land
    private static MassifTarn? TryTarn(ulong hash, MassifHorn[] horns, float baseHeight)
    {
        if (SplitMix64.Unit(hash, 40) >= WildMassifConfig.TarnChance) return null;
        var a = horns[0];
        var b = horns[1];
        var bestRise = float.MaxValue;
        var tx = 0f;
        var tz = 0f;
        for (var t = 0.3f; t <= 0.7f; t += 0.025f)
        {
            var x = MathUtils.Lerp(a.X, b.X, t);
            var z = MathUtils.Lerp(a.Z, b.Z, t);
            var rise = HornRise(horns, a.Height, x, z, out _, out _, out _, out _);
            if (rise >= bestRise) continue;
            bestRise = rise;
            tx = x;
            tz = z;
        }
        // The water fills the basin to its spill: the lowest ground just past its lip, so the lake brims its saddle
        // instead of lying at the bottom of a gully between the horns' lobes
        var radius = MathUtils.Lerp(WildMassifConfig.TarnMinRadius, WildMassifConfig.TarnMaxRadius,
            SplitMix64.Unit(hash, 41));
        // Every horn keeps its upper flank: the tarn shrinks until its lip stays clear of the tips, or is dropped
        foreach (var horn in horns)
        {
            var dx = horn.X - tx;
            var dz = horn.Z - tz;
            var room = MathF.Sqrt(dx * dx + dz * dz) - WildMassifConfig.TarnTipClearance * horn.Radius
                       - WildMassifConfig.RimWidth;
            radius = MathF.Min(radius, room / (1f + WildMassifConfig.TarnLobing));
        }
        if (radius < WildMassifConfig.TarnMinRadius * 0.6f) return null;
        var lip = radius * (1f + WildMassifConfig.TarnLobing) + WildMassifConfig.RimWidth;
        var spill = float.MaxValue;
        for (var k = 0; k < SpillPoints; k++)
        {
            var angle = k * MathF.Tau / SpillPoints;
            spill = MathF.Min(spill, HornRise(horns, a.Height, tx + MathF.Cos(angle) * lip,
                tz + MathF.Sin(angle) * lip, out _, out _, out _, out _));
        }
        var surface = (int)MathF.Floor(baseHeight + spill - WildMassifConfig.TarnSink);
        var tarn = new MassifTarn(tx, tz, radius, surface, new LobedOutline(hash, 42, WildMassifConfig.TarnLobing));
        if (surface + WildMassifConfig.RimHeight >= WorldGenerationConfig.DynamicReliefCeilingHeight) return null;

        // The water and its lip must lie in the massif's full body; the dam beyond may fade into the land
        var reach = radius * (1f + WildMassifConfig.TarnLobing) + WildMassifConfig.RimWidth + 1f;
        if (!HoldsTarn(horns, tx, tz)) return null;
        for (var ring = 1; ring <= 2; ring++)
        for (var k = 0; k < TerrainSites.RimPoints; k++)
        {
            TerrainSites.RimPoint(tx, tz, reach * ring / 2f, k, out var x, out var z);
            if (!HoldsTarn(horns, x, z)) return null;
        }
        return tarn;
    }

    // Points round a tarn's lip sampled for its spill height
    private const int SpillPoints = 16;

    // Whether a tarn may shape (x, z): water-holding land with no river near, well inside the horns' faded foot (the
    // margin covers the warp)
    private static bool HoldsTarn(MassifHorn[] horns, float x, float z)
    {
        var nearest = float.MaxValue;
        foreach (var horn in horns) nearest = MathF.Min(nearest, horn.Distance(x, z));
        if (nearest >= WildMassifConfig.FadeStart - 0.1f) return false;
        var biome = BiomeClassifier.BiomeWeights(x, z, out _, out var desert);
        if (desert > 0f || !WaterBodies.CanHoldSurfaceWater(biome)) return false;
        return WaterBodies.UndriedRiverWeight(x, z, 0f, out var riverReach) <= 0f && riverReach == float.MaxValue;
    }
}
