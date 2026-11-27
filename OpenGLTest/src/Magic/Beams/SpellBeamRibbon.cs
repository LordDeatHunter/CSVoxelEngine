using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Magic.Beams;

/// <summary>
/// The quad a beam's laser is drawn as (GL-free): one flat ribbon from the hand to the landing, turned about its own axis
/// to face the camera, <see cref="SpellConfig.BeamHalfWidthBlocks"/> to either side. Texture x runs along the beam in
/// units of <see cref="SpellConfig.BeamPulseBlocks"/> (the flicker's wavelength in <c>spell-beam-fragment.glsl</c>), y
/// 0..1 across; the vertex color is the sRGB with the beam's <see cref="SpellBeams.Alpha"/> in alpha.
/// </summary>
public static class SpellBeamRibbon
{
    /// <summary>Four vertices a beam.</summary>
    public const int VerticesPerBeam = 4;

    /// <summary>Writes one beam's ribbon at <paramref name="offset"/> of <paramref name="into"/> as seen from
    /// <paramref name="camera"/>; returns the vertices written (0 for a beam too short to draw or no room left).</summary>
    public static int Build(SpellBeam beam, Vector3 camera, Vertex[] into, int offset)
    {
        var axis = beam.To - beam.From;
        var length = axis.Length();
        if (length < 1e-3f || offset + VerticesPerBeam > into.Length) return 0;
        var color = Rgba.FromFloat(beam.ColorSrgb.X, beam.ColorSrgb.Y, beam.ColorSrgb.Z, SpellBeams.Alpha(beam.Age));
        var along = length / SpellConfig.BeamPulseBlocks;
        var sideFrom = Side(axis, camera - beam.From);
        var sideTo = Side(axis, camera - beam.To);
        into[offset] = new Vertex(beam.From - sideFrom, color, new Vector2(0f, 0f));
        into[offset + 1] = new Vertex(beam.From + sideFrom, color, new Vector2(0f, 1f));
        into[offset + 2] = new Vertex(beam.To + sideTo, color, new Vector2(along, 1f));
        into[offset + 3] = new Vertex(beam.To - sideTo, color, new Vector2(along, 0f));
        return VerticesPerBeam;
    }

    // Half the ribbon's width, across the beam and square to the line of sight at that end
    private static Vector3 Side(Vector3 axis, Vector3 toCamera)
    {
        var side = Vector3.Cross(axis, toCamera);
        if (side.LengthSquared() < 1e-10f) side = Vector3.Cross(axis, Vector3.UnitY);
        if (side.LengthSquared() < 1e-10f) side = Vector3.UnitX;
        return Vector3.Normalize(side) * SpellConfig.BeamHalfWidthBlocks;
    }
}
