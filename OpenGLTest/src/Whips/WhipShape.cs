using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Whips;

/// <summary>One drawn piece of a lash: the Blockbench project it is and where it lies.</summary>
public readonly record struct WhipPiece(string Model, Matrix4x4 Frame);

/// <summary>
/// Lays a whip's models along its lash, GL-free and shared by the game's renderer and DevStudio: a piece between every two
/// points, squeezed to the lash's thickness there, a knot on every so many and the tip at the end. Each piece carries on
/// the turn of the one before it, so barbs keep to their side of the lash instead of spinning as it bends.
/// </summary>
internal static class WhipShape
{
    // Each piece runs into the next by this share of its thickness, so a bend shows no gap
    private const float Overlap = 0.45f;

    // Knots and tips are authored at the handle's own scale, which a hand holds at half its size
    internal const float FittingScale = HeldItemPose.HeldItemScale;

    /// <summary>Fills <paramref name="pieces"/> with what the lash of <paramref name="whip"/> along
    /// <paramref name="points"/> is drawn as for an eye at <paramref name="viewer"/>, one kind of piece after the
    /// other.</summary>
    public static void Lay(ReadOnlySpan<Vector3> points, WhipProfile whip, Vector3 viewer, List<WhipPiece> pieces)
    {
        pieces.Clear();
        var last = points.Length - 1;
        if (last < 1) return;
        Span<Matrix4x4> turns = stackalloc Matrix4x4[last];
        Turns(points, turns);
        for (var i = 0; i < last; i++)
        {
            var thick = whip.ThicknessAt((i + 0.5f) / last) * NearShare(points[i], viewer);
            var length = Vector3.Distance(points[i], points[i + 1]) + thick * Overlap;
            pieces.Add(new WhipPiece(whip.SegmentModel, Matrix4x4.CreateScale(thick, length, thick) * turns[i]
                * Matrix4x4.CreateTranslation(points[i])));
        }
        if (whip.Knot is { } knot)
            for (var i = knot.Every; i < last; i += knot.Every)
            {
                var size = whip.ThicknessAt(i / (float)last) / whip.Thickness * FittingScale * NearShare(points[i], viewer);
                pieces.Add(new WhipPiece(knot.Model, Matrix4x4.CreateScale(size) * turns[i]
                    * Matrix4x4.CreateTranslation(points[i])));
            }
        if (whip.TipModel is { } tip)
            pieces.Add(new WhipPiece(tip, Matrix4x4.CreateScale(FittingScale * NearShare(points[last], viewer)) * turns[last - 1]
                * Matrix4x4.CreateTranslation(points[last])));
    }

    // A lash passing close by a first-person eye is drawn thinner, or one piece of it would cover the view
    private static float NearShare(Vector3 at, Vector3 viewer) =>
        Math.Clamp(Vector3.Distance(at, viewer) / WhipConfig.FullWidthDistance, WhipConfig.MinWidthShare, 1f);

    // The turn that carries +Y onto each stretch of the lash, its side carried on from the stretch before
    private static void Turns(ReadOnlySpan<Vector3> points, Span<Matrix4x4> turns)
    {
        var way = Vector3.UnitY;
        var side = Vector3.Zero;
        for (var i = 0; i < turns.Length; i++)
        {
            var step = points[i + 1] - points[i];
            if (step.LengthSquared() > 1e-10f) way = Vector3.Normalize(step);
            side -= way * Vector3.Dot(side, way);
            if (side.LengthSquared() < 1e-6f)
                side = Vector3.Cross(MathF.Abs(way.Y) < 0.8f ? Vector3.UnitY : Vector3.UnitX, way);
            side = Vector3.Normalize(side);
            var front = Vector3.Cross(side, way);
            turns[i] = new Matrix4x4(side.X, side.Y, side.Z, 0f, way.X, way.Y, way.Z, 0f, front.X, front.Y, front.Z, 0f,
                0f, 0f, 0f, 1f);
        }
    }
}
