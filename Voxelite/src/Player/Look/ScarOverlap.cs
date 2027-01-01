using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace VoxelEngine.Player.Look;

/// <summary>Whether two scars run into each other: their painted texels meet or touch, corners included, so there is always a texel
/// of plain skin between two that do not. It is judged where the texels lie on the body (<see cref="BodySheet"/>), since a cut may
/// run over the edge between two faces that are far apart in the sheet. GL-free.</summary>
internal static class ScarOverlap
{
    // Of a texel, for what the positions lose in rounding
    private const float Slack = 0.02f;

    /// <summary>Where the texels of <paramref name="paint"/> lie on the body, by part.</summary>
    internal static Dictionary<string, BodySheet.Spot[]> SpotsOf(LookImage paint) =>
        Enumerable.Range(0, paint.Pixels.Length / 4).Where(texel => paint.Pixels[texel * 4 + 3] != 0)
            .Select(texel => BodySheet.At(texel % paint.Width, texel / paint.Width)
                ?? throw new InvalidOperationException($"The texel {texel % paint.Width}, {texel / paint.Width} is on no part of the body."))
            .GroupBy(spot => spot.Part).ToDictionary(part => part.Key, part => part.ToArray());

    /// <summary>The middle of what <paramref name="paint"/> paints, on the body (blocks, model space).</summary>
    internal static Vector3 MiddleOf(LookImage paint)
    {
        var points = SpotsOf(paint).Values.SelectMany(spots => spots).Select(spot => spot.Point).ToArray();
        return points.Aggregate(Vector3.Zero, (sum, point) => sum + point) / points.Length;
    }

    internal static bool Touch(Dictionary<string, BodySheet.Spot[]> a, Dictionary<string, BodySheet.Spot[]> b)
    {
        foreach (var (part, spots) in a)
            if (b.TryGetValue(part, out var others) && Array.Exists(spots, spot => Array.Exists(others, other => Touch(spot, other))))
                return true;
        return false;
    }

    private static bool Touch(in BodySheet.Spot a, in BodySheet.Spot b)
    {
        var apart = a.Point - b.Point;
        var reach = a.Texel * (1f + Slack);
        return MathF.Abs(apart.X) <= reach.X && MathF.Abs(apart.Y) <= reach.Y && MathF.Abs(apart.Z) <= reach.Z;
    }
}
