using System;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Magic.Beams;

/// <summary>
/// The quad a beam's laser is drawn as (GL-free): one flat ribbon from its start to its end, turned about its own axis
/// to face the camera, <see cref="HalfWidth"/> to either side. Texture x runs along the beam in blocks from its start
/// (so the moving outer layer of <c>spell-beam-fragment.glsl</c> streams away from the staff), y 0..1 across; the
/// vertex color is the sRGB with the beam's <see cref="SpellBeam.Strength"/> in alpha.
/// </summary>
public static class SpellBeamRibbon
{
    /// <summary>Four vertices a beam.</summary>
    public const int VerticesPerBeam = 4;

    /// <summary>Half the ribbon's width in blocks: <see cref="SpellConfig.BeamHalfWidthBlocks"/>, times
    /// its own <see cref="SpellBeam.Width"/> and <see cref="SpellConfig.ChannelWidthScale"/> for a held channel, thinned by a
    /// strength short of whole (never
    /// under 0.35 of it, so a fading beam stays a line).</summary>
    public static float HalfWidth(SpellBeam beam) =>
        SpellConfig.BeamHalfWidthBlocks * beam.Width * (beam.Held ? SpellConfig.ChannelWidthScale : 1f)
        * MathUtils.Lerp(0.35f, 1f, MathUtils.Clamp01(beam.Strength));

    /// <summary>Writes one beam's ribbon at <paramref name="offset"/> of <paramref name="into"/> as seen from
    /// <paramref name="camera"/>; returns the vertices written (0 for a beam too short or too faint to draw, or no
    /// room left).</summary>
    public static int Build(SpellBeam beam, Vector3 camera, Vertex[] into, int offset)
    {
        var axis = beam.To - beam.From;
        var length = axis.Length();
        if (length < 1e-3f || beam.Strength <= 0f || offset + VerticesPerBeam > into.Length) return 0;
        var color = Rgba.FromFloat(beam.ColorSrgb.X, beam.ColorSrgb.Y, beam.ColorSrgb.Z, MathUtils.Clamp01(beam.Strength));
        // An end close to the camera (the staff in the first-person hand) is narrowed to a share of its distance
        var half = HalfWidth(beam);
        var sideFrom = Side(axis, camera - beam.From)
            * MathF.Min(half, Vector3.Distance(camera, beam.From) * SpellConfig.NearSizeShare);
        var sideTo = Side(axis, camera - beam.To)
            * MathF.Min(half, Vector3.Distance(camera, beam.To) * SpellConfig.NearSizeShare);
        into[offset] = new Vertex(beam.From - sideFrom, color, new Vector2(0f, 0f));
        into[offset + 1] = new Vertex(beam.From + sideFrom, color, new Vector2(0f, 1f));
        into[offset + 2] = new Vertex(beam.To + sideTo, color, new Vector2(length, 1f));
        into[offset + 3] = new Vertex(beam.To - sideTo, color, new Vector2(length, 0f));
        return VerticesPerBeam;
    }

    // The unit direction across the beam, square to the line of sight at that end
    private static Vector3 Side(Vector3 axis, Vector3 toCamera)
    {
        var side = Vector3.Cross(axis, toCamera);
        if (side.LengthSquared() < 1e-10f) side = Vector3.Cross(axis, Vector3.UnitY);
        if (side.LengthSquared() < 1e-10f) side = Vector3.UnitX;
        return Vector3.Normalize(side);
    }
}
