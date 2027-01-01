using System;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Effects.Flora;

/// <summary>
/// GL-free twin of <c>FloraPush</c> in test-vertex.glsl and shadow-vertex.glsl: how far the bodies near a rooted plant move
/// one of its vertices. The plant leans as a whole, straight away from each body, by where its stem stands
/// (<see cref="StemCode"/>) and never by where the vertex is, so a plant neither splits around a body nor breaks between
/// its two cells. Its sway weight, 0 at the root, says how much of the lean a vertex takes.
/// </summary>
public static class FloraPush
{
    /// <summary>The farthest any plant's vertex is moved sideways, in blocks.</summary>
    public const float MaxLeanBlocks = FloraPushConfig.LeanShare * StemCode.MaxHeight;

    /// <summary>How far a plant's vertex is moved, in blocks.</summary>
    /// <param name="local">The vertex in its mesh's own space.</param>
    /// <param name="origin">Where that space starts in the world; kept apart so nothing is lost far from the world's
    /// origin.</param>
    /// <param name="weight">Its sway weight (<see cref="Vertex.SwayWeight"/>).</param>
    /// <param name="code">Its <see cref="StemCode"/>.</param>
    /// <param name="at">Each body's middle x, feet y, middle z and radius (<see cref="FloraPushField.At"/>).</param>
    /// <param name="bodies">Each body's height and strength (<see cref="FloraPushField.Bodies"/>).</param>
    public static Vector3 Offset(Vector3 local, Vector3 origin, float weight, ushort code, ReadOnlySpan<Vector4> at,
        ReadOnlySpan<Vector4> bodies)
    {
        var height = StemCode.Decode(code).Height;
        var stem = StemCode.StemOf(new Vector2(local.X, local.Z), code);
        var root = origin.Y + local.Y - height * MathF.Sqrt(weight);
        var lean = Vector2.Zero;
        var press = 0f;
        for (var i = 0; i < at.Length; i++)
        {
            var body = at[i];
            var away = new Vector2(origin.X - body.X, origin.Z - body.Z) + stem;
            var distance = away.Length();
            if (distance >= body.W + FloraPushConfig.ReachBlocks) continue;
            var gap = MathF.Max(MathF.Max(body.Y - (root + height), root - (body.Y + bodies[i].X)), 0f);
            var share = (1f - MathUtils.SmoothStep(body.W, body.W + FloraPushConfig.ReachBlocks, distance))
                        * (1f - MathUtils.SmoothStep(0f, FloraPushConfig.GapFadeBlocks, gap)) * bodies[i].Y;
            // Inside the body the lean shrinks to nothing at its middle, so it turns over smoothly as the body passes
            lean += away / MathF.Max(distance, body.W) * share;
            press = MathF.Max(press, share);
        }

        lean /= MathF.Max(lean.Length(), 1f);
        return new Vector3(lean.X * FloraPushConfig.LeanShare, -press * FloraPushConfig.PressShare,
            lean.Y * FloraPushConfig.LeanShare) * (weight * height);
    }

    /// <summary>The box a vertex may be pushed over, as the corners' offsets from it; nothing for one that is no
    /// plant's.</summary>
    internal static (Vector3 Low, Vector3 High) ReachOf(in Vertex vertex)
    {
        if (!vertex.IsRooted) return default;
        var share = vertex.SwayWeight * StemCode.Decode(vertex.WaterSurface).Height;
        var side = FloraPushConfig.LeanShare * share;
        return (new Vector3(-side, -FloraPushConfig.PressShare * share, -side), new Vector3(side, 0f, side));
    }

    /// <summary>How much of a full push a body of this size gives, 0..1.</summary>
    public static float StrengthOf(float radius, float height) => MathUtils.Clamp01(
        MathF.Min(radius / FloraPushConfig.FullRadius, height / FloraPushConfig.FullHeight));
}
