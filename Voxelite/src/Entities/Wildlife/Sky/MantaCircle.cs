using System;
using System.Numerics;

namespace VoxelEngine.Entities.Wildlife.Sky;

/// <summary>The level circle a <see cref="SkyManta"/> flies round, always the same way about. GL-free.</summary>
/// <param name="Center">The middle of the circle, at the height it is flown at.</param>
/// <param name="Radius">How far out it is flown, in blocks.</param>
public readonly record struct MantaCircle(Vector3 Center, float Radius)
{
    /// <summary>The point of the circle at <paramref name="angle"/> radians.</summary>
    public Vector3 At(float angle) =>
        Center + new Vector3(MathF.Cos(angle) * Radius, 0f, MathF.Sin(angle) * Radius);

    /// <summary>The angle <paramref name="position"/> stands at, seen from the middle.</summary>
    public float AngleOf(Vector3 position) => MathF.Atan2(position.Z - Center.Z, position.X - Center.X);

    /// <summary>The point <paramref name="lead"/> radians further round than <paramref name="position"/>: steering for it
    /// carries a flyer round, and brings one off the circle back to it.</summary>
    public Vector3 Ahead(Vector3 position, float lead) => At(AngleOf(position) + lead);

    /// <summary>The unit direction of flight at <paramref name="position"/>.</summary>
    public Vector3 HeadingAt(Vector3 position)
    {
        var (sin, cos) = MathF.SinCos(AngleOf(position));
        return new Vector3(-sin, 0f, cos);
    }

    /// <summary>The circle of <paramref name="radius"/> that a flyer at <paramref name="position"/> heading along the
    /// unit <paramref name="heading"/> is already on.</summary>
    public static MantaCircle Beside(Vector3 position, Vector3 heading, float radius) =>
        new(position + new Vector3(-heading.Z, 0f, heading.X) * radius, radius);

    /// <summary>The circle of the <paramref name="n"/>th mate flying on this one: a little wider and higher each.</summary>
    public MantaCircle ForMate(int n) =>
        new(Center + Vector3.UnitY * (n * SkyMantaConfig.MateHeightStepBlocks), Radius + n * SkyMantaConfig.MateRadiusStepBlocks);
}
