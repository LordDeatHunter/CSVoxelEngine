using System;
using System.Numerics;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>The outline a <see cref="GroundMark"/> covers.</summary>
public enum GroundMarkShape
{
    /// <summary>An annular sector about <see cref="GroundMark.Origin"/>: a cone, a disc or a ring.</summary>
    Sector,

    /// <summary>A rectangle running from <see cref="GroundMark.Origin"/> along <see cref="GroundMark.Forward"/>.</summary>
    Strip,
}

/// <summary>
/// One patch of ground an attack is about to strike, as plain data (GL-free): what a winding-up boss lays down so a
/// player sees exactly where the blow will land, drawn as a translucent tinted decal by <c>GroundMarkRenderer</c> from
/// <see cref="GroundMarkMesh"/>. <see cref="Fill01"/> is how far the wind-up is (0 just marked, 1 the blow lands): the
/// decal fills in from its origin outward as the blow nears.
/// </summary>
/// <param name="Shape">Its outline.</param>
/// <param name="Origin">A sector's center or a strip's start, at the ground it lies on.</param>
/// <param name="Forward">The unit ground-plane direction a sector is centered on or a strip runs along.</param>
/// <param name="Inner">A sector's inner radius; a strip's half width.</param>
/// <param name="Outer">A sector's outer radius; a strip's length.</param>
/// <param name="HalfAngle">A sector's half angle in radians (pi for a whole disc or ring); unused by a strip.</param>
/// <param name="Fill01">How far the wind-up is, 0..1.</param>
/// <param name="ColorSrgb">Its sRGB tint.</param>
public readonly record struct GroundMark(GroundMarkShape Shape, Vector3 Origin, Vector3 Forward, float Inner, float Outer,
    float HalfAngle, float Fill01, Vector3 ColorSrgb)
{
    /// <summary>A cone (an annular sector from <paramref name="inner"/> to <paramref name="outer"/>) of
    /// <paramref name="halfAngle"/> radians either side of <paramref name="forward"/>.</summary>
    public static GroundMark Cone(Vector3 origin, Vector3 forward, float inner, float outer, float halfAngle, float fill,
        Vector3 colorSrgb) =>
        new(GroundMarkShape.Sector, origin, forward, inner, outer, Math.Clamp(halfAngle, 0f, MathF.PI), fill, colorSrgb);

    /// <summary>A whole disc of <paramref name="radius"/>.</summary>
    public static GroundMark Disc(Vector3 origin, float radius, float fill, Vector3 colorSrgb) =>
        new(GroundMarkShape.Sector, origin, Vector3.UnitX, 0f, radius, MathF.PI, fill, colorSrgb);

    /// <summary>A whole ring from <paramref name="inner"/> to <paramref name="outer"/>.</summary>
    public static GroundMark Ring(Vector3 origin, float inner, float outer, float fill, Vector3 colorSrgb) =>
        new(GroundMarkShape.Sector, origin, Vector3.UnitX, inner, outer, MathF.PI, fill, colorSrgb);

    /// <summary>A strip <paramref name="halfWidth"/> to either side of the line from <paramref name="origin"/> along
    /// <paramref name="forward"/> for <paramref name="length"/>.</summary>
    public static GroundMark Strip(Vector3 origin, Vector3 forward, float length, float halfWidth, float fill,
        Vector3 colorSrgb) =>
        new(GroundMarkShape.Strip, origin, forward, halfWidth, length, 0f, fill, colorSrgb);

    /// <summary>Whether a ground point (its height ignored) lies inside the mark.</summary>
    public bool Covers(Vector3 point)
    {
        var offset = new Vector3(point.X - Origin.X, 0f, point.Z - Origin.Z);
        var forward = Vector3.Normalize(new Vector3(Forward.X, 0f, Forward.Z));
        if (Shape == GroundMarkShape.Strip)
        {
            var along = Vector3.Dot(offset, forward);
            var across = MathF.Abs(Vector3.Dot(offset, new Vector3(-forward.Z, 0f, forward.X)));
            return along >= 0f && along <= Outer && across <= Inner;
        }
        var distance = offset.Length();
        if (distance < Inner || distance > Outer) return false;
        if (HalfAngle >= MathF.PI || distance < 1e-5f) return true;
        var cos = Vector3.Dot(offset / distance, forward);
        return MathF.Acos(Math.Clamp(cos, -1f, 1f)) <= HalfAngle;
    }
}
