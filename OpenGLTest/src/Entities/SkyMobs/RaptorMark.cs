using System;
using System.Numerics;
using VoxelEngine.Particles.Telegraphs;

namespace VoxelEngine.Entities.SkyMobs;

/// <summary>
/// The patch of ground a <see cref="Galeraptor"/>'s attack is about to strike, as plain data: laid down when the
/// attack is fixed (a swoop's line, a gust's cone, the spot under a boulder) and gone when it has struck. The
/// authoritative raptor lays it; a client's mirror takes it from the wire (<see cref="Galeraptor.MirrorMark"/>), so
/// both draw the same decal (<see cref="ToGround"/>) and the hit tests read the very outline that was shown
/// (<see cref="Covers"/>).
/// </summary>
/// <param name="Kind">What it announces.</param>
/// <param name="Origin">A strip's start, a cone's apex or a disc's center, at the ground it lies on.</param>
/// <param name="Forward">The unit ground-plane direction a strip runs along or a cone opens toward.</param>
/// <param name="Length">A strip's length, a cone's range or a disc's radius.</param>
/// <param name="Total">The seconds from when it was laid to its strike.</param>
/// <param name="Left">The seconds still to run.</param>
public readonly record struct RaptorMark(RaptorMarkKind Kind, Vector3 Origin, Vector3 Forward, float Length, float Total,
    float Left)
{
    /// <summary>How far its decal has filled in, 0..1: whole at the strike.</summary>
    public float Fill01 => Total <= 0f ? 1f : Math.Clamp(1f - Left / Total, 0f, 1f);

    /// <summary>The same mark <paramref name="seconds"/> later.</summary>
    public RaptorMark After(float seconds) => this with { Left = MathF.Max(0f, Left - seconds) };

    /// <summary>Its decal in <paramref name="colorSrgb"/>: the exact ground it strikes.</summary>
    public GroundMark ToGround(Vector3 colorSrgb) => Kind switch
    {
        RaptorMarkKind.Swoop => GroundMark.Strip(Origin, Forward, Length, GaleraptorConfig.SwoopMarkHalfWidth, Fill01,
            colorSrgb),
        RaptorMarkKind.Gust => GroundMark.Cone(Origin, Forward, 0f, Length,
            MathUtils.ToRadians(GaleraptorConfig.GustHalfAngleDegrees), Fill01, colorSrgb),
        _ => GroundMark.Disc(Origin, Length, Fill01, colorSrgb),
    };

    /// <summary>Whether a ground point (its height ignored) lies inside the mark.</summary>
    public bool Covers(Vector3 point) => ToGround(default).Covers(point);

    /// <summary>The strip of a swoop from <paramref name="start"/> along <paramref name="forward"/>.</summary>
    public static RaptorMark Swoop(Vector3 start, Vector3 forward, float length, float seconds) =>
        new(RaptorMarkKind.Swoop, start, forward, length, seconds, seconds);

    /// <summary>The cone of a gust from <paramref name="apex"/> toward <paramref name="forward"/>.</summary>
    public static RaptorMark Gust(Vector3 apex, Vector3 forward, float seconds) =>
        new(RaptorMarkKind.Gust, apex, forward, GaleraptorConfig.GustRangeBlocks, seconds, seconds);

    /// <summary>The disc under a boulder about <paramref name="center"/>.</summary>
    public static RaptorMark Boulder(Vector3 center, float seconds) =>
        new(RaptorMarkKind.Boulder, center, Vector3.UnitX, GaleraptorConfig.BoulderRadius, seconds, seconds);
}
