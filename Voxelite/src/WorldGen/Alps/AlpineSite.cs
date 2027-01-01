using System;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Alps;

/// <summary>One ridge of an <see cref="AlpineSite"/>: how far across the region its crest line lies, and the crest's rise
/// over the valley floors.</summary>
internal readonly record struct AlpineRidge(float Across, float Rise, int Salt)
{
    /// <summary>The share of its rise the crest keeps, every <see cref="AlpineConfig.KeptStep"/> blocks from one end of the
    /// region to the other: it sinks toward land that carries no region, so the ridge has room for its whole width all the
    /// way.</summary>
    internal float[] Kept { get; init; } = [];

    /// <summary>The share kept <paramref name="along"/> a region of this half length.</summary>
    internal float KeptAt(float along, float halfLength)
    {
        var at = Math.Clamp((along + halfLength) / AlpineConfig.KeptStep, 0f, Kept.Length - 1.001f);
        var knot = (int)at;
        return MathUtils.Lerp(Kept[knot], Kept[knot + 1], MathUtils.SmoothStep(0f, 1f, at - knot));
    }
}

/// <summary>A horn standing on ridge <c>Ridge</c>, <c>Along</c> it, with its rise over the valley floors and the radius of
/// its foot. <c>X</c>, <c>Z</c> is where that lies in the world, the bend taken in: a horn stands straight on a bent
/// ridge.</summary>
internal readonly record struct AlpineHorn(int Ridge, float Along, float Across, float Rise, float Radius, float Phase,
    float X, float Z);

/// <summary>Where column (<c>X</c>, <c>Z</c>) lies in a region: along and across the ridges, their common bend taken out, and
/// the blocks to the region's rim (0 or less outside).</summary>
internal readonly record struct AlpineSpot(float X, float Z, float Along, float Across, float Edge);

/// <summary>
/// One accepted alpine region (<see cref="AlpineRegions"/>): its middle, the heading of its ridges, the side their ramps
/// face, its ridges and horns, the land it stands on and the trails up it. Immutable and a pure function of its cell and
/// the seed, so it is safe in the verdict cache.
/// </summary>
internal sealed class AlpineSite(float x, float z, float headingX, float headingZ, float halfLength, float halfWidth)
{
    internal float X { get; } = x;
    internal float Z { get; } = z;
    internal float HalfLength { get; } = halfLength;
    internal float HalfWidth { get; } = halfWidth;

    /// <summary>+1 or -1: the side across the ridges their walls face; the ramps face the other.</summary>
    internal int WallSide { get; init; } = 1;

    /// <summary>The mean height of the land the region stands on.</summary>
    internal float Base { get; init; }

    /// <summary>The valley floors' height.</summary>
    internal float Floor => FloorOver(Base);

    internal static float FloorOver(float ground) => MathF.Max(ground + AlpineConfig.ValleyLift, AlpineConfig.LeastFloor);

    internal AlpineRidge[] Ridges { get; init; } = [];

    /// <summary>The horns, the highest first.</summary>
    internal AlpineHorn[] Horns { get; init; } = [];

    /// <summary>The ways up on foot. Set once, before the site is published.</summary>
    internal RangeTrail[] Trails { get; set; } = [];

    /// <summary>The farthest a column of a region of these measures can lie from its middle.</summary>
    internal static float ReachOf(float halfLength, float halfWidth) =>
        MathF.Sqrt(halfLength * halfLength + halfWidth * halfWidth) + 1.5f * AlpineConfig.BendBlocks;

    internal float Reach { get; } = ReachOf(halfLength, halfWidth);

    /// <summary>The world point at (<paramref name="along"/>, <paramref name="across"/>) before the bend.</summary>
    internal (float X, float Z) PointAt(float along, float across) =>
        (X + headingX * along - headingZ * across, Z + headingZ * along + headingX * across);

    /// <summary>The offset (<paramref name="dx"/>, <paramref name="dz"/>) turned along and across the ridges.</summary>
    internal (float Along, float Across) Turned(float dx, float dz) => (dx * headingX + dz * headingZ, dz * headingX - dx * headingZ);

    /// <summary>Where (<paramref name="px"/>, <paramref name="pz"/>), its bend already added, lies in the region.</summary>
    internal (float Along, float Across) FrameOf(float px, float pz) => Turned(px - X, pz - Z);

    /// <summary>Blocks from (<paramref name="along"/>, <paramref name="across"/>) in to the smooth rim of a rounded
    /// rectangle.</summary>
    internal float EdgeAt(float along, float across)
    {
        var (a, b) = (MathF.Abs(along) / HalfLength, MathF.Abs(across) / HalfWidth);
        return (1f - MathF.Cbrt(a * a * a + b * b * b)) * MathF.Min(HalfLength, HalfWidth);
    }

    /// <summary>The nearest point of any trail within <paramref name="reach"/> blocks of (x, z).</summary>
    internal bool TryTrail(float px, float pz, float reach, out TrailPoint nearest)
    {
        nearest = default;
        var found = false;
        foreach (var trail in Trails)
        {
            if (!trail.TryNearest(px, pz, reach, out var point) || found && point.Past >= nearest.Past) continue;
            (nearest, found) = (point, true);
        }
        return found;
    }
}
