using System;

namespace VoxelEngine.WorldGen.Ocean;

/// <summary>
/// One hashed seamount of <see cref="OceanRelief"/>: an ellipse of its own size, heading and
/// stretch whose outline is roughened by a detail noise, with a profile picked by its kind. Pure
/// data plus pure shape math, so two sites never look alike and none is a cone.
/// </summary>
internal readonly struct OceanSeamount(int x, int z, int peak, float radius, float heading, float stretch,
    float exponent, OceanSeamountKind kind)
{
    /// <summary>
    /// The farthest a column can sit from a site center and still be raised: the largest radius
    /// grown by the outline roughness, plus the column warp.
    /// </summary>
    internal static readonly int MaxReach =
        (int)MathF.Ceiling(WorldFeatureConfig.OceanSeamountMaxRadius * (1f + WorldFeatureConfig.OceanSeamountRoughness)
                           + WorldFeatureConfig.OceanSeamountWarpAmplitude);

    private readonly float _cos = MathF.Cos(heading);
    private readonly float _sin = MathF.Sin(heading);

    /// <summary>Whether the warped point can lie inside the roughened outline at all (a cheap box reject).</summary>
    internal bool MayReach(float warpedX, float warpedZ)
    {
        var limit = radius * (1f + WorldFeatureConfig.OceanSeamountRoughness);
        return MathF.Abs(warpedX - x) < limit && MathF.Abs(warpedZ - z) < limit;
    }

    /// <summary>
    /// The site's profile at a warped point, 0 outside its outline rising to 1 at the summit.
    /// <paramref name="detail"/> (-1..1) pushes the outline in and out so it is ragged.
    /// </summary>
    internal float ShapeAt(float warpedX, float warpedZ, float detail)
    {
        var dx = warpedX - x;
        var dz = warpedZ - z;
        var along = dx * _cos + dz * _sin;
        var across = (dz * _cos - dx * _sin) * stretch;
        var distance = MathF.Sqrt(along * along + across * across) / radius
                       + detail * WorldFeatureConfig.OceanSeamountRoughness;
        if (distance >= 1f) return 0f;

        var flank = MathUtils.SmoothStep(1f - Math.Max(distance, 0f));
        return kind == OceanSeamountKind.Guyot
            ? Math.Min(1f, flank * WorldFeatureConfig.OceanSeamountGuyotOvershoot)
            : MathF.Pow(flank, exponent);
    }

    /// <summary>The floor under the site: <paramref name="baseTop"/> lifted toward the peak (or as high as the site's radius allows) by <paramref name="shape"/>; never lower.</summary>
    internal float Raise(float baseTop, float shape)
    {
        if (shape <= 0f || peak <= baseTop) return baseTop;

        // A narrow site stays low: the summit rises no more than its radius allows, so no mount is a spire
        var lift = Math.Min(peak - baseTop, radius * WorldFeatureConfig.OceanSeamountMaxAspect) * shape;
        if (kind != OceanSeamountKind.Terraced) return baseTop + lift;

        var steps = lift / WorldFeatureConfig.OceanSeamountTerraceStep;
        var bench = MathF.Floor(steps);
        var riser = MathUtils.SmoothStep(WorldFeatureConfig.OceanSeamountTerraceRiserStart, 1f, steps - bench);
        return baseTop + (bench + riser) * WorldFeatureConfig.OceanSeamountTerraceStep;
    }
}
