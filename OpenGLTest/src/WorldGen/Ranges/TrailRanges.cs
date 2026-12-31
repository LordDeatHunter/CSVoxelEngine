using System;
using VoxelEngine.WorldGen.Alps;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// Trailed ranges (Dynamic worlds only): the <see cref="Great"/> ranges, about twice as high as a craggy range, which stand
/// through the block clouds to bare rock and snow, and the <see cref="Mid"/> ranges, craggy-sized mountains between
/// them. Both share the craggy body (<see cref="CraggyRanges"/>: its section, ledges, ribs and hollows)
/// under skylines of their own, and each carries at least one <see cref="RangeTrail"/> that climbs unbroken from its foot to
/// near its top, cut under hanging rock in some stretches and standing out on a shoulder in others
/// (<see cref="TrailShape"/>). A great range takes the place of a craggy one where it finds no free ground; every other craggy
/// range stands exactly as it would without them. A pure function of position and the seed, safe on any thread.
/// </summary>
internal static class TrailRanges
{
    internal static readonly TrailRangeLattice Great = new(new TrailRangeTier
    {
        CellBlocks = TrailRangeConfig.GreatCellBlocks, Salt = TrailRangeConfig.GreatSalt, Chance = TrailRangeConfig.GreatChance,
        HalfLength = (TrailRangeConfig.GreatMinHalfLength, TrailRangeConfig.GreatMaxHalfLength),
        Width = (TrailRangeConfig.GreatMinWidth, TrailRangeConfig.GreatMaxWidth),
        Height = (TrailRangeConfig.GreatMinHeight, TrailRangeConfig.GreatMaxHeight),
        MinClampedHeight = TrailRangeConfig.GreatMinClampedHeight, MaxBend = TrailRangeConfig.GreatMaxBend,
        Ceiling = TrailRangeConfig.CeilingHeight, Teeth = TrailRangeConfig.GreatTeeth,
        RibBlocks = TrailRangeConfig.GreatRibBlocks, Great = true,
    });

    internal static readonly TrailRangeLattice Mid = new(new TrailRangeTier
    {
        CellBlocks = TrailRangeConfig.MidCellBlocks, Salt = TrailRangeConfig.MidSalt, Chance = TrailRangeConfig.MidChance,
        HalfLength = (TrailRangeConfig.MidMinHalfLength, TrailRangeConfig.MidMaxHalfLength),
        Width = (TrailRangeConfig.MidMinWidth, TrailRangeConfig.MidMaxWidth),
        Height = (TrailRangeConfig.MidMinHeight, TrailRangeConfig.MidMaxHeight),
        MinClampedHeight = TrailRangeConfig.MidMinClampedHeight, MaxBend = TrailRangeConfig.MidMaxBend,
        Ceiling = WorldGenerationConfig.DynamicReliefCeilingHeight, Teeth = TrailRangeConfig.MidTeeth,
        RibBlocks = CraggyRangeConfig.RibBlocks, Great = false,
    });

    internal static bool Active => WorldSeed.Profile == WorldGenProfile.Dynamic && TrailRangeConfig.Enabled > 0f;

    /// <summary>Builds the noise from the current seed; <see cref="WorldSeed.Apply(int, WorldGenProfile)"/> runs it between
    /// worlds, after the craggy ranges' own.</summary>
    internal static void Reseed() => TrailShape.Reseed();

    /// <summary>Drops every cached verdict, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        Great.ResetCache();
        Mid.ResetCache();
    }

    /// <summary>The range's effect on column (x, z); the identity (default) off every range and in a Legacy world.</summary>
    internal static CraggyColumn Sample(float x, float z, in CraggyClimate climate)
    {
        if (!Active) return default;
        var site = At(x, z, out var spot);
        if (site is null) return default;
        var gate = CraggyRanges.Gate(x, z, climate);
        return gate <= 0f ? default : Evaluate(site, spot, x, z, gate);
    }

    private static TrailRangeSite? At(float x, float z, out CraggySpot spot) => Great.At(x, z, out spot) ?? Mid.At(x, z, out spot);

    private static CraggyColumn Evaluate(TrailRangeSite site, in CraggySpot spot, float x, float z, float gate)
    {
        var (body, tier) = (site.Body, site.Tier);
        var flank = CraggyRanges.FlankOf(body, spot, x, z, gate);
        if (flank.Rise <= 0f) return default;
        var fade = MathUtils.SmoothStep(0f, CraggyRangeConfig.FootFadeRise, flank.Rise);
        var rise = CraggyRanges.Dress(body, spot, flank, tier.RibBlocks, out var flat, out var rib);
        rise += tier.Teeth * MathUtils.SmoothStep(0.72f, 0.97f, spot.Climb * gate) * CraggyRanges.TeethAt(spot.Along, site.TeethPhase);
        var baseHeight = body.BaseAt(spot.Along);
        rise = MathF.Min(rise, tier.Ceiling - baseHeight);

        // A hollow under a trail, or beside one, would take the ground from under it
        var trailed = site.TryTrail(x, z, TrailRangeConfig.HollowGap, out var trail);
        var hollow = !trailed && spot.Facing >= 1f && fade >= 1f
                     && CraggyHollows.Shape(body, spot, flank, baseHeight, ref rise, ref flat);
        var surface = CraggyRanges.SurfaceOf(flank, fade, flat, rib);
        // Bare in every biome from there up: grass by the foot and rock, then snow, over it
        if (surface == CraggySurface.Green
            && baseHeight + rise >= MathF.Max(CraggyRangeConfig.GreenTopHeight, baseHeight + TrailRangeConfig.GreenRise))
            surface = CraggySurface.Bare;
        // The high meadow: a whole ramp of turf on one side, the shoulders and ledges on the other
        if (body.MeadowSide != 0 && fade >= 1f && !hollow)
            surface = Meadow(body, spot, flank, surface, flat, tier.Ceiling - baseHeight, ref rise);
        var column = new CraggyColumn(baseHeight + rise, fade, surface, flat >= 1f,
            hollow, gate) { OwnCeiling = tier.Ceiling, Alpine = body.MeadowSide != 0 && fade >= 1f };
        return trailed && trail.Distance < TrailRangeConfig.ShapeReach ? TrailShape.Cut(column, trail, x, z) : column;
    }

    private static CraggySurface Meadow(CraggyRangeSite body, in CraggySpot spot, in CraggyRanges.Flank flank,
        CraggySurface surface, float flat, float room, ref float rise)
    {
        var salt = (int)(body.Hash & 1023) + spot.Side;
        var turf = AlpineTurf.At(spot.Contour, (1f - spot.Climb) * spot.Width, spot.Climb, salt);
        if (spot.Side != body.MeadowSide)
            return surface != CraggySurface.Bare || flat >= 1f || flank.Slope < CraggyRangeConfig.BareSlope ? turf.Surface : surface;
        if (flank.Slope > AlpineConfig.MeadowMaxSlope) return CraggySurface.Bare;
        // The fins and ribs stand off the paths and grow in from the foot
        rise = MathF.Min(rise + turf.Lift * (1f - flat) * MathUtils.SmoothStep(14f, 40f, flank.Rise) * spot.Facing, room);
        return turf.Surface;
    }

    /// <summary>The cells the hollows take out of a trailed range's column (<see cref="CraggyRanges.HollowCells"/>).</summary>
    internal static UInt128 HollowCells(float x, float z, float gate, int height, out int bandBase)
    {
        bandBase = height;
        if (At(x, z, out var spot) is not { } site) return UInt128.Zero;
        var flank = CraggyRanges.FlankOf(site.Body, spot, x, z, gate);
        return CraggyHollows.CellsOf(site.Body, spot, flank, site.Body.BaseAt(spot.Along), height, out bandBase);
    }

    /// <summary>Whether a trailed range's body runs within <paramref name="distance"/> of (x, z)
    /// (<see cref="CraggyRanges.IsNear"/>).</summary>
    internal static bool IsNear(float x, float z, float distance) =>
        Active && (Great.IsNear(x, z, distance) || Mid.IsNear(x, z, distance));

    /// <summary>Whether a trail runs within <paramref name="distance"/> of (x, z).</summary>
    internal static bool HasTrailNear(float x, float z, float distance) =>
        Active && (Great.HasTrailNear(x, z, distance) || Mid.HasTrailNear(x, z, distance));

    /// <summary>0..1 how far the meadow tint covers the grass at (x, z): nothing off the great ranges that carry one.</summary>
    internal static float MeadowTint(float x, float z) =>
        Active && Great.At(x, z, out var spot) is { Body.MeadowSide: not 0 } ? MathUtils.SmoothStep(0.05f, 0.3f, spot.Climb) : 0f;

    /// <summary>Whether a great range takes the place of a craggy one: their bodies would run into each other.</summary>
    internal static bool TakesPlaceOf(CraggyRangeSite craggy) => Active && Great.Crowds(craggy);

    /// <summary>How many blocks higher than on other land the altitude's snow begins at (x, z): nothing off the great
    /// ranges, more over a warm or a dry climate.</summary>
    internal static float SnowLift(float x, float z)
    {
        if (!Active || Great.At(x, z, out var spot) is not { } site) return 0f;
        var warm = TerrainStrata.IsArid(TerrainGenerator.BiomeAt(x, z));
        var lift = warm ? TrailRangeConfig.WarmSnowLift : TrailRangeConfig.SnowLift;
        if (site.Body.MeadowSide == spot.Side) lift = MathF.Max(lift, AlpineConfig.MeadowSnowLift);
        return lift * MathUtils.SmoothStep(0f, 0.15f, spot.Climb);
    }

    /// <summary>Whether a trailed range's steep face at (x, z) sheds its snow, in patches, so rock shows through the white.</summary>
    internal static bool ShedsSnow(float x, float z)
    {
        if (!Active || At(x, z, out var spot) is not { } site) return false;
        var flank = CraggyRanges.FlankOf(site.Body, spot, x, z, 1f);
        return flank.Slope > TrailRangeConfig.SnowShedSlope + 0.7f * flank.Form;
    }

    /// <summary>0..1 how far the block clouds have thinned out at (x, z) toward a great range's rock: 1 where its flank comes
    /// near them, so none lies against a face, in a hollow or on a trail.</summary>
    internal static float CloudGap(float x, float z)
    {
        if (!Active || Great.At(x, z, out _) is not { } site) return 0f;
        var surface = CraggyRanges.SmoothRise(site.Body, x, z, out var spot) + site.Body.BaseAt(spot.Along);
        return MathUtils.SmoothStep(WorldGenerationConfig.CloudSlabBottomY - TrailRangeConfig.CloudThinDepth,
            WorldGenerationConfig.CloudSlabBottomY - TrailRangeConfig.CloudEndDepth, surface);
    }
}
