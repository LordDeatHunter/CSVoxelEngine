using System;
using System.Numerics;
using VoxelEngine.Entities.BossMarks;
using VoxelEngine.Particles.Telegraphs;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// One patch of ground a <see cref="MagmaElemental"/>'s attack is about to strike, as plain data: laid down the moment
/// the attack is announced and struck when its clock runs out. The authoritative fight lays and bills it; a client's
/// mirror takes every live one from the wire (<see cref="MagmaElemental.MirrorMarks"/>), so both draw the same decal
/// (<see cref="ToGround"/>) and burst it the same way. Its outline follows its <see cref="Kind"/>: a ring, a disc, a
/// sector (<see cref="Inner"/> to <see cref="Outer"/>, <see cref="HalfAngle"/> either side of <see cref="Yaw"/>) or a
/// strip (<see cref="Inner"/> to either side of the line from <see cref="Origin"/> along <see cref="Yaw"/> for
/// <see cref="Outer"/>).
/// </summary>
/// <param name="Id">Its number among its boss's marks, by which a mirror tells one from the next.</param>
/// <param name="Kind">What it announces.</param>
/// <param name="Origin">A sector's center or a strip's start, at the ground it lies on.</param>
/// <param name="Yaw">The ground-plane angle (atan2 of z over x) a sector is centered on or a strip runs along.</param>
/// <param name="Inner">A sector's inner radius; a strip's half width.</param>
/// <param name="Outer">A sector's outer radius; a strip's length.</param>
/// <param name="HalfAngle">A sector's half angle in radians (pi for a whole disc or ring).</param>
/// <param name="Total">The seconds from when it was laid to its strike.</param>
/// <param name="Left">The seconds still to run.</param>
/// <param name="Fill">The last seconds over which its decal fills in (the whole of <see cref="Total"/> for most).</param>
public readonly record struct MagmaMark(int Id, MagmaMarkKind Kind, Vector3 Origin, float Yaw, float Inner, float Outer,
    float HalfAngle, float Total, float Left, float Fill) : IBossMark<MagmaMark>
{
    /// <summary>Whether the outline is a strip rather than a sector.</summary>
    public bool IsStrip => Kind is MagmaMarkKind.Surge or MagmaMarkKind.Lance;

    /// <summary>The unit ground-plane direction of <see cref="Yaw"/>.</summary>
    public Vector3 Forward => new(MathF.Cos(Yaw), 0f, MathF.Sin(Yaw));

    /// <summary>How far its decal has filled in, 0..1: nothing until its last <see cref="Fill"/> seconds, whole at the strike.</summary>
    public float Fill01 => Fill <= 0f ? 1f : Math.Clamp(1f - Left / Fill, 0f, 1f);

    /// <summary>The middle of the ground it covers: where its burst plays.</summary>
    public Vector3 Center => IsStrip
        ? Origin + Forward * (Outer * 0.5f)
        : Origin + Forward * (HalfAngle >= MathF.PI ? 0f : (Inner + Outer) * 0.5f);

    /// <inheritdoc />
    public MagmaMark Numbered(int id) => this with { Id = id };

    /// <inheritdoc />
    public MagmaMark After(float seconds) => this with { Left = Left - seconds };

    /// <summary>Its decal in <paramref name="colorSrgb"/>: the exact ground it strikes.</summary>
    public GroundMark ToGround(Vector3 colorSrgb) => IsStrip
        ? GroundMark.Strip(Origin, Forward, Outer, Inner, Fill01, colorSrgb)
        : GroundMark.Cone(Origin, Forward, Inner, Outer, HalfAngle, Fill01, colorSrgb);

    /// <summary>Whether a ground point (its height ignored) lies inside the mark.</summary>
    public bool Covers(Vector3 point) => ToGround(default).Covers(point);

    /// <summary>A whole disc.</summary>
    public static MagmaMark Disc(MagmaMarkKind kind, Vector3 center, float radius, float seconds) =>
        new(0, kind, center, 0f, 0f, radius, MathF.PI, seconds, seconds, seconds);

    /// <summary>A sector from <paramref name="inner"/> to <paramref name="outer"/>, <paramref name="halfAngle"/> either
    /// side of <paramref name="yaw"/>, filling in over its last <paramref name="fill"/> seconds.</summary>
    public static MagmaMark Sector(MagmaMarkKind kind, Vector3 center, float yaw, float inner, float outer,
        float halfAngle, float seconds, float fill) =>
        new(0, kind, center, yaw, inner, outer, halfAngle, seconds, seconds, MathF.Min(fill, seconds));

    /// <summary>A strip (<paramref name="kind"/> must be one <see cref="IsStrip"/> names) <paramref name="halfWidth"/> to either side of the line from <paramref name="start"/> along
    /// <paramref name="yaw"/> for <paramref name="length"/>, filling in over its last <paramref name="fill"/> seconds.</summary>
    public static MagmaMark Strip(MagmaMarkKind kind, Vector3 start, float yaw, float length, float halfWidth,
        float seconds, float fill) =>
        new(0, kind, start, yaw, halfWidth, length, 0f, seconds, seconds, MathF.Min(fill, seconds));
}
