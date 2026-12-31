using System;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// One ledge path of a <see cref="CraggyRangeSite"/>: a slanting surface the flank is cut back to, <c>Level</c> blocks
/// over the base at the range's middle and climbing <c>Grade</c> per block along the crest. Where it meets the flank it
/// leaves a path that rises the same way.
/// </summary>
internal readonly record struct CraggyLedge(float Level, float Grade, float Width)
{
    /// <summary>The path's rise over the base at <paramref name="along"/> blocks along the crest.</summary>
    internal float RiseAt(float along) => Level + Grade * along;
}

/// <summary>Where a column lies on a range's body: <c>Along</c> the axis, the signed side of the crest, <c>Contour</c>
/// blocks round the flank (what the ribs, ledge ends and hollows are laid out on), <c>Climb</c> the 0..1 way up from the
/// foot (0 or less off the body), the local half width and how squarely the column faces the flank rather than the axis'
/// far end.</summary>
internal readonly record struct CraggySpot(float Along, int Side, float Contour, float Climb, float Width, float Facing);

/// <summary>
/// One accepted craggy range (<see cref="CraggyRanges"/>): its middle and heading, the crest line's bend, the half width
/// and its swell, the crest's rise and the base land at evenly spaced knots, and its ledges. Immutable and a pure function
/// of its cell and the seed, so it is safe in the verdict cache.
/// </summary>
internal sealed class CraggyRangeSite(float x, float z, float headingX, float headingZ, float halfLength, float width,
    float bend, float bendPhase, float widthPhase, ulong hash)
{
    /// <summary>Knots along the crest line, end to end.</summary>
    internal const int Knots = 6;

    internal float X { get; } = x;
    internal float Z { get; } = z;
    internal float HalfLength { get; } = halfLength;
    internal float Width { get; } = width;
    internal ulong Hash { get; } = hash;

    /// <summary>The crest's rise over the base at each knot.</summary>
    internal float[] Crest { get; init; } = new float[Knots];

    /// <summary>The land under the range at each knot.</summary>
    internal float[] Base { get; init; } = new float[Knots];

    internal CraggyLedge[] Ledges { get; init; } = [];

    /// <summary>The side of the crest, -1 or 1, that is one even ramp under a high meadow (<see cref="Alps.AlpineTurf"/>),
    /// or 0 on a range without one.</summary>
    internal int MeadowSide { get; private init; }

    /// <summary>The same range with a meadow ramp on one side.</summary>
    internal CraggyRangeSite WithMeadow(int side) =>
        new(X, Z, headingX, headingZ, HalfLength, Width, bend, bendPhase, widthPhase, Hash)
        {
            Crest = Crest, Base = Base, Ledges = Ledges, ExtraReach = ExtraReach, MeadowSide = side,
        };

    /// <summary>The farthest a column of the range can lie from its middle, the outline's warp included.</summary>
    internal float Reach => ReachOf(HalfLength, Width) + ExtraReach;

    /// <summary>What a crest line bent further than <see cref="CraggyRangeConfig.MaxBend"/> adds to the reach.</summary>
    internal float ExtraReach { get; init; }

    internal static float ReachOf(float halfLength, float width) =>
        halfLength + width * (1f + CraggyRangeConfig.WidthVariation) + CraggyRangeConfig.MaxBend * 0.5f
        + CraggyRangeConfig.WarpBlocks * 1.5f + 1f;

    /// <summary>The crest line's point <paramref name="along"/> blocks from the middle, moved <paramref name="aside"/>
    /// blocks off it.</summary>
    internal (float X, float Z) CrestPoint(float along, float aside = 0f)
    {
        var across = BendAt(along) + aside;
        return (X + headingX * along - headingZ * across, Z + headingZ * along + headingX * across);
    }

    /// <summary>Where (<paramref name="px"/>, <paramref name="pz"/>) lies on the body.</summary>
    internal CraggySpot Locate(float px, float pz)
    {
        var dx = px - X;
        var dz = pz - Z;
        var along = dx * headingX + dz * headingZ;
        var across = dz * headingX - dx * headingZ - BendAlong(along);
        var past = MathF.Abs(along) - HalfLength;
        var side = across < 0f ? -1 : 1;
        var distance = MathF.Abs(across);
        var localWidth = Width * (1f + CraggyRangeConfig.WidthVariation
            * MathF.Sin(along * (MathF.Tau / 310f) + widthPhase + side));
        var contour = along;
        var facing = 1f;
        if (past > 0f)
        {
            // The round end: the contour runs on round it by the angle, until it faces straight along the axis
            var angle = MathF.Atan2(past, distance);
            contour = MathF.Sign(along) * (HalfLength + localWidth * 0.6f * angle);
            facing = 1f - MathUtils.SmoothStep(1.05f, 1.45f, angle);
            distance = MathF.Sqrt(past * past + distance * distance);
        }
        // The two sides swell differently; round the ends they come back together so no seam runs off the tip
        localWidth = MathUtils.Lerp(Width, localWidth, facing);
        return new CraggySpot(along, side, contour, 1f - distance / localWidth, localWidth, facing);
    }

    /// <summary>The crest's rise over the base at <paramref name="along"/>.</summary>
    internal float CrestAt(float along) => KnotAt(Crest, along);

    /// <summary>The height of the land under the range at <paramref name="along"/>.</summary>
    internal float BaseAt(float along) => KnotAt(Base, along);

    /// <summary>Where knot <paramref name="k"/> lies along the crest.</summary>
    internal float KnotAlong(int k) => HalfLength * (2f * k / (Knots - 1) - 1f);

    // The bend holds its end value past the crest line's ends, where the round ends stand
    private float BendAlong(float along) => BendAt(Math.Clamp(along, -HalfLength, HalfLength));

    private float BendAt(float along) =>
        0.5f * bend * (MathF.Sin(along * (MathF.Tau / 520f) + bendPhase) - MathF.Sin(bendPhase));

    private float KnotAt(float[] knots, float along)
    {
        var t = Math.Clamp((along / HalfLength + 1f) * 0.5f, 0f, 1f) * (Knots - 1);
        var k = Math.Min((int)t, Knots - 2);
        return MathUtils.Lerp(knots[k], knots[k + 1], MathUtils.SmoothStep(t - k));
    }
}
