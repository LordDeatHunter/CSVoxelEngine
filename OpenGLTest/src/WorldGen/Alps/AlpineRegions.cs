using System;
using System.Threading;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>
/// Alpine regions (Dynamic worlds only): rare mountain countries in the temperate land, far larger than any single range.
/// Several broad ridges run side by side, all tilted the same way, with a long grass slope on one side and bands of cliff
/// over a steeper one on the other (<see cref="AlpineShape"/>), wide valleys lie between them and one to three horns tower
/// over the rest; a trail climbs from the valley to the saddle beside the highest. One candidate per
/// <see cref="AlpineConfig.CellBlocks"/> cell, wholly inside it, so a column asks a single cell. A region owns its ground:
/// the older ranges, massifs and towers under it end at its rim and every later land form and lake keeps off it
/// (<see cref="RangeSites.IsNear"/>). A pure function of position and the seed, safe on any thread.
/// </summary>
internal static class AlpineRegions
{
    private static readonly GenerationalCache<(int X, int Z), AlpineSite?> Cache =
        new(AlpineConfig.CacheCapacity, AlpineConfig.CacheGenerations);

    private static readonly Func<(int X, int Z), AlpineSite?> BuildSiteFor = AlpineVerdict.Build;

    internal static bool Active => WorldSeed.Profile == WorldGenProfile.Dynamic && AlpineConfig.Enabled > 0f;

    /// <summary>The biomes whose high ground can carry meadows: grass land that is neither cold nor scorched.</summary>
    internal static bool GrowsMeadows(Biome biome) => BiomeTraits.GrassFilled(biome) && biome != Biome.Taiga;

    /// <summary>Builds the noises from the current seed; <see cref="WorldSeed.Apply(int, WorldGenProfile)"/> runs it between
    /// worlds.</summary>
    internal static void Reseed()
    {
        AlpineTurf.Reseed();
        AlpineShape.Reseed();
        AlpineFlank.Reseed();
    }

    /// <summary>Drops every cached verdict, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        Cache.Clear();
        Interlocked.Increment(ref _epoch);
    }

    // A thread's last cell, stamped with the cache epoch
    private static int _epoch = 1;
    [ThreadStatic] private static AlpineSite? _site;
    [ThreadStatic] private static int _cellX;
    [ThreadStatic] private static int _cellZ;
    [ThreadStatic] private static int _siteEpoch;

    /// <summary>The cached verdict of cell (gx, gz): its region, or null.</summary>
    internal static AlpineSite? SiteAt(int gx, int gz) => Cache.GetOrAdd((gx, gz), BuildSiteFor);

    private static int CellOf(float v) => (int)MathF.Floor(v / AlpineConfig.CellBlocks);

    // The region whose reach holds (x, z), or null
    private static AlpineSite? SiteOver(float x, float z)
    {
        if (!Active) return null;
        var (gx, gz, epoch) = (CellOf(x), CellOf(z), Volatile.Read(ref _epoch));
        if (_siteEpoch != epoch || _cellX != gx || _cellZ != gz)
        {
            var found = SiteAt(gx, gz);
            (_site, _cellX, _cellZ, _siteEpoch) = (found, gx, gz, epoch);
        }
        if (_site is not { } site) return null;
        var (dx, dz) = (x - site.X, z - site.Z);
        return dx * dx + dz * dz < site.Reach * site.Reach ? site : null;
    }

    /// <summary>0..1 how much of a region the land at (x, z) carries: nothing in the sea, a desert, a marsh, scorched or
    /// frozen land, or on an extreme range.</summary>
    internal static float HeldAt(float x, float z, in CraggyClimate climate)
    {
        var held = CraggyRanges.ClimateGate(x, z, climate);
        if (held <= 0f) return 0f;
        BiomeClassifier.SampleClimate(x, z, out var temperature, out var humidity);
        var tundra = MathF.Min(BiomeClassifier.ColdOf(temperature) * (0.5f / WorldGenerationConfig.ColdBiomeMinCold),
            BiomeClassifier.DryOf(humidity));
        held *= 1f - MathUtils.SmoothStep(AlpineConfig.TundraStart, AlpineConfig.TundraEnd, tundra);
        return held <= 0f ? 0f : held * (1f - MathUtils.SmoothStep(0f, 0.25f, ExtremeRanges.Profile(x, z, climate.Ocean)));
    }

    /// <summary>Where (x, z) lies on <paramref name="site"/>, its climate read here.</summary>
    internal static AlpineSpot SpotOn(AlpineSite site, float x, float z) =>
        AlpineShape.Locate(site, x, z, HeldAt(x, z, CraggyClimate.At(x, z)));

    private static bool TryLocate(float x, float z, out AlpineSite site, out AlpineSpot spot)
    {
        spot = default;
        site = SiteOver(x, z)!;
        if (site is null) return false;
        spot = SpotOn(site, x, z);
        return spot.Edge > 0f;
    }

    private static float FadeOf(in AlpineSpot spot) => MathUtils.SmoothStep(0f, AlpineConfig.RimFade, spot.Edge);

    /// <summary>The region's column at (x, z), standing on <paramref name="land"/>, the land without any range: the default
    /// off every region.</summary>
    internal static CraggyColumn Sample(float x, float z, float land, in CraggyClimate climate)
    {
        if (SiteOver(x, z) is not { } site) return default;
        var spot = AlpineShape.Locate(site, x, z, HeldAt(x, z, climate));
        if (spot.Edge <= 0f) return default;
        var face = AlpineShape.At(site, spot);
        // The valley's own hills give out up the slopes, so a trail lies on the slope alone
        var floor = MathUtils.Lerp(AlpineShape.FloorAt(site, spot, land), site.Floor,
            MathUtils.SmoothStep(0f, TrailRangeConfig.StartRise - 3f, face.Rise) * MathUtils.SmoothStep(0f, AlpineConfig.RidgeRunOut, spot.Edge));
        var column = new CraggyColumn(floor + face.Rise, FadeOf(spot), face.Surface, false, false, 1f)
        {
            OwnCeiling = TrailRangeConfig.CeilingHeight, Hold = FadeOf(spot), Alpine = true,
        };
        return site.TryTrail(x, z, AlpineTrailCut.Reach, out var trail) ? AlpineTrailCut.Cut(column, trail) : column;
    }

    /// <summary>Whether a region reaches within <paramref name="distance"/> of (x, z). Reads only the verdicts, which never
    /// read a height with this term in it, so any land form's or lake's verdict may ask.</summary>
    internal static bool IsNear(float x, float z, float distance)
    {
        if (!Active) return false;
        for (var gx = CellOf(x - distance); gx <= CellOf(x + distance); gx++)
        for (var gz = CellOf(z - distance); gz <= CellOf(z + distance); gz++)
        {
            if (SiteAt(gx, gz) is not { } site) continue;
            var (dx, dz, cull) = (x - site.X, z - site.Z, site.Reach + distance);
            if (dx * dx + dz * dz < cull * cull && AlpineShape.Locate(site, x, z, 1f).Edge > -distance) return true;
        }
        return false;
    }

    /// <summary>Whether (x, z) lies in a region past its rim, where the region alone shapes the land and the snow.</summary>
    internal static bool Owns(float x, float z) => TryLocate(x, z, out _, out var spot) && FadeOf(spot) >= 0.5f;

    /// <summary>Whether the region's column at (x, z) holds snow all year: a shaded gully or the hollow under a wall.</summary>
    internal static bool HoldsSnow(float x, float z) =>
        TryLocate(x, z, out var site, out var spot) && AlpineShape.At(site, spot).Snow;

    /// <summary>0..1 how far the region's meadow tint covers (x, z).</summary>
    internal static float TintAt(float x, float z) => TryLocate(x, z, out _, out var spot) ? FadeOf(spot) : 0f;

    /// <summary>0..1 how much of the climate's cold lays snow at (x, z): a region stands green in the snowy taiga, with
    /// snow in its high gullies only (<see cref="HoldsSnow"/>).</summary>
    internal static float SnowKept(float x, float z) => 1f - TintAt(x, z);

    /// <summary>0..1 how much of a river's channel is left at (x, z): it narrows to nothing just inside the rim.</summary>
    internal static float RiverKept(float x, float z) =>
        TryLocate(x, z, out _, out var spot) ? 1f - MathUtils.SmoothStep(0f, 0.4f * AlpineConfig.RimFade, spot.Edge) : 1f;

    /// <summary>0..1 how far the block clouds have thinned out over (x, z): none hangs in a region, whose ridges stand near
    /// them and whose horns stand through.</summary>
    internal static float CloudGap(float x, float z) => TintAt(x, z);

    /// <summary>0..1 how much of the funky terrain's reshaping is left at (x, z): none inside a region.</summary>
    internal static float FunkShare(float x, float z) => 1f - TintAt(x, z);

    /// <summary>Whether a trail runs within <paramref name="distance"/> of (x, z).</summary>
    internal static bool HasTrailNear(float x, float z, float distance) =>
        SiteOver(x, z) is { } site && site.TryTrail(x, z, distance + TrailRangeConfig.MaxHalfWidth, out _);

    /// <summary>The tree gate's hook: stands of trees on the lower slopes, hardly one on the valley floors
    /// and none high up or in the rubble. <paramref name="relativeHash"/>
    /// is the candidate's hash over its species' density.</summary>
    internal static bool ClearsTree(float x, float z, float relativeHash)
    {
        if (!TryLocate(x, z, out var site, out var spot)) return false;
        var face = AlpineShape.At(site, spot);
        if (face.Rise > AlpineConfig.TreeTopRise || face.Surface is CraggySurface.Loose or CraggySurface.Bare or CraggySurface.Pale) return true;
        var wood = AlpineTurf.WoodAt(x, z) * MathUtils.SmoothStep(3f, 14f, face.Rise)
                   * MathUtils.SmoothStep(AlpineConfig.TreeTopRise, 0.6f * AlpineConfig.TreeTopRise, face.Rise);
        return relativeHash >= MathUtils.Lerp(1f, MathUtils.Lerp(AlpineConfig.TreeKeep, AlpineConfig.WoodKeep, wood), FadeOf(spot));
    }
}
