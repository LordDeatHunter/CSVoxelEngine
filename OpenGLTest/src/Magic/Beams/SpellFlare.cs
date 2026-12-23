using System;
using System.Numerics;
using VoxelEngine.Data;

namespace VoxelEngine.Magic.Beams;

/// <summary>
/// One additive flare a spell shows at a point, as plain data: the glow at a staff's tip (a spell ready, a cast
/// leaving, a channel held) or the mark where a held channel lands. Drawn by <see cref="SpellBeamRenderer"/> as a
/// quad facing the camera.
/// </summary>
/// <param name="At">Its center.</param>
/// <param name="ColorSrgb">Its sRGB color.</param>
/// <param name="Radius">Half the quad's edge, in blocks.</param>
/// <param name="Alpha">Its opacity, 0..1.</param>
/// <param name="Glow">The share of its light the bloom blurs, 0..1.</param>
/// <param name="Kind">What it is drawn as.</param>
public readonly record struct SpellFlare(Vector3 At, Vector3 ColorSrgb, float Radius, float Alpha, float Glow,
    SpellFlareKind Kind)
{
    /// <summary>Four vertices a flare.</summary>
    public const int VerticesPerFlare = 4;

    /// <summary>
    /// Writes the flare's quad into <paramref name="into"/> as seen from <paramref name="camera"/>: square to the line
    /// of sight, texture 0..1 across it, no larger than <see cref="SpellConfig.NearSizeShare"/> of its distance, pulled <see cref="SpellConfig.FlareNudgeBlocks"/> toward the camera so it
    /// shows in front of the staff's head or the face it sits on. Returns the vertices written (0 for one too faint,
    /// too small or at the camera itself).
    /// </summary>
    public int Build(Vector3 camera, Vertex[] into)
    {
        var toCamera = camera - At;
        var distance = toCamera.Length();
        if (Alpha <= 0f || Radius <= 0f || distance < 1e-3f || into.Length < VerticesPerFlare) return 0;
        var back = toCamera / distance;
        var right = Vector3.Cross(Vector3.UnitY, back);
        right = right.LengthSquared() < 1e-8f ? Vector3.UnitX : Vector3.Normalize(right);
        var up = Vector3.Cross(back, right);
        var center = At + back * MathF.Min(SpellConfig.FlareNudgeBlocks, distance * 0.5f);
        var color = Rgba.FromFloat(ColorSrgb.X, ColorSrgb.Y, ColorSrgb.Z, MathUtils.Clamp01(Alpha));
        var radius = MathF.Min(Radius, distance * SpellConfig.NearSizeShare);
        into[0] = new Vertex(center - (right + up) * radius, color, new Vector2(0f, 0f));
        into[1] = new Vertex(center + (right - up) * radius, color, new Vector2(1f, 0f));
        into[2] = new Vertex(center + (right + up) * radius, color, new Vector2(1f, 1f));
        into[3] = new Vertex(center - (right - up) * radius, color, new Vector2(0f, 1f));
        return VerticesPerFlare;
    }
}
