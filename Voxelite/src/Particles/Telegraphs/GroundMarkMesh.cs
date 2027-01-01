using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// Tessellates <see cref="GroundMark"/>s into flat quads for <c>GroundMarkRenderer</c> (GL-free). Every quad lies
/// <see cref="LiftBlocks"/> over its mark's ground; its texture coordinate x runs 0 at the origin (a sector's inner
/// radius, a strip's start) to 1 at the far edge, y runs 0..1 across the lane or around the arc. Its vertex color is the mark's sRGB with the
/// mark's <see cref="GroundMark.Fill01"/> in alpha, which <c>ground-mark-fragment.glsl</c> reads for the fill and the
/// rim.
/// </summary>
public static class GroundMarkMesh
{
    /// <summary>How far over the ground a mark is drawn, clear of even the highest shaking block.</summary>
    public const float LiftBlocks = JuiceConfig.TelegraphTrembleHeight + 0.01f;

    /// <summary>Arc segments of a whole circle; a sector takes its share, at least one.</summary>
    public const int CircleSegments = 48;

    /// <summary>The most quads one build writes; marks past it are left out.</summary>
    public const int MaxQuads = 4096;

    /// <summary>The vertices <see cref="MaxQuads"/> quads take.</summary>
    public const int MaxVertices = MaxQuads * 4;

    /// <summary>Writes every mark's quads into <paramref name="into"/> (four vertices a quad) and returns the vertex
    /// count, never more than the buffer holds.</summary>
    public static int Build(IReadOnlyList<GroundMark> marks, Vertex[] into)
    {
        var count = 0;
        foreach (var mark in marks)
        {
            var forward = new Vector3(mark.Forward.X, 0f, mark.Forward.Z);
            forward = forward.LengthSquared() > 1e-8f ? Vector3.Normalize(forward) : Vector3.UnitX;
            var color = Rgba.FromFloat(mark.ColorSrgb.X, mark.ColorSrgb.Y, mark.ColorSrgb.Z, Math.Clamp(mark.Fill01, 0f, 1f));
            var origin = mark.Origin + new Vector3(0f, LiftBlocks, 0f);
            count = mark.Shape == GroundMarkShape.Strip
                ? Strip(origin, forward, mark, color, into, count)
                : Sector(origin, forward, mark, color, into, count);
        }
        return count;
    }

    // Textureless marks use Vertex.Layer as flags for ground-mark-fragment.glsl.
    internal const ushort Lane = 1;
    internal const ushort Closed = 2;
    internal const ushort Hollow = 4;

    // One quad from the start to the far end of the strip
    private static int Strip(Vector3 origin, Vector3 forward, in GroundMark mark, Rgba color, Vertex[] into, int count)
    {
        if (count + 4 > into.Length || mark.Outer <= 0f || mark.Inner <= 0f) return count;
        var side = new Vector3(-forward.Z, 0f, forward.X) * mark.Inner;
        var end = origin + forward * mark.Outer;
        into[count++] = Corner(origin - side, color, Lane, 0f, 0f);
        into[count++] = Corner(origin + side, color, Lane, 0f, 1f);
        into[count++] = Corner(end + side, color, Lane, 1f, 1f);
        into[count++] = Corner(end - side, color, Lane, 1f, 0f);
        return count;
    }

    // The sector's arc in segments, one quad from the inner to the outer radius each
    private static int Sector(Vector3 origin, Vector3 forward, in GroundMark mark, Rgba color, Vertex[] into, int count)
    {
        if (mark.Outer <= mark.Inner) return count;
        var segments = Math.Max(1, (int)MathF.Ceiling(CircleSegments * mark.HalfAngle / MathF.PI));
        var start = MathF.Atan2(forward.Z, forward.X) - mark.HalfAngle;
        var step = 2f * mark.HalfAngle / segments;
        var whole = mark.HalfAngle >= MathF.PI - 1e-4f;
        var flags = (ushort)((whole ? Closed : 0) | (mark.Inner > 0f ? Hollow : 0));
        for (var s = 0; s < segments && count + 4 <= into.Length; s++)
        {
            var a0 = start + s * step;
            var a1 = a0 + step;
            var d0 = new Vector3(MathF.Cos(a0), 0f, MathF.Sin(a0));
            var d1 = new Vector3(MathF.Cos(a1), 0f, MathF.Sin(a1));
            var v0 = (float)s / segments;
            var v1 = (float)(s + 1) / segments;
            // At a fan's shared tip interpolate angle * radius, then divide in the shader.
            // This keeps all triangles continuous along the spokes, including the wrap at a full turn.
            into[count++] = Corner(origin + d0 * mark.Inner, color, flags, 0f, mark.Inner > 0f ? v0 : 0f);
            into[count++] = Corner(origin + d1 * mark.Inner, color, flags, 0f, mark.Inner > 0f ? v1 : 0f);
            into[count++] = Corner(origin + d1 * mark.Outer, color, flags, 1f, v1);
            into[count++] = Corner(origin + d0 * mark.Outer, color, flags, 1f, v0);
        }
        return count;
    }

    private static Vertex Corner(Vector3 position, Rgba color, ushort flags, float along, float across) =>
        new(position, color, new Vector2(along, across), flags);
}
