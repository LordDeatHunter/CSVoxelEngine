using System.Numerics;
using VoxelEngine.Particles.Telegraphs;

namespace VoxelEngine.Entities.SkyMobs;

/// <summary>
/// The patch of ground a <see cref="Galeraptor"/>'s attack will strike, as plain data: fixed as the attack is aimed (a
/// gust's cone, the spot under a boulder) and gone when it has struck, so a target that walks out of it meanwhile is
/// missed (<see cref="Covers"/>). The authoritative raptor's alone: nothing draws it, since only a boss's attacks are marked
/// on the ground (<see cref="BossGroundMarks"/>), and no client is told of it.
/// </summary>
/// <param name="Kind">The attack it belongs to.</param>
/// <param name="Origin">A cone's apex or a disc's center, at the ground it lies on.</param>
/// <param name="Forward">The unit ground-plane direction a cone opens toward.</param>
/// <param name="Length">A cone's range or a disc's radius.</param>
public readonly record struct RaptorMark(RaptorMarkKind Kind, Vector3 Origin, Vector3 Forward, float Length)
{
    /// <summary>Whether a ground point (its height ignored) lies inside it.</summary>
    public bool Covers(Vector3 point)
    {
        var ground = Kind == RaptorMarkKind.Gust
            ? GroundMark.Cone(Origin, Forward, 0f, Length, MathUtils.ToRadians(GaleraptorConfig.GustHalfAngleDegrees), 0f, default)
            : GroundMark.Disc(Origin, Length, 0f, default);
        return ground.Covers(point);
    }

    /// <summary>The cone of a gust from <paramref name="apex"/> toward <paramref name="forward"/>.</summary>
    public static RaptorMark Gust(Vector3 apex, Vector3 forward) =>
        new(RaptorMarkKind.Gust, apex, forward, GaleraptorConfig.GustRangeBlocks);

    /// <summary>The disc under a boulder about <paramref name="center"/>.</summary>
    public static RaptorMark Boulder(Vector3 center) =>
        new(RaptorMarkKind.Boulder, center, Vector3.UnitX, GaleraptorConfig.BoulderRadius);
}
