using System;
using System.Numerics;

namespace VoxelEngine.Railway;

/// <summary>
/// The sixteen directions track is laid in (every 22.5 degrees, index 0 along +X, turning toward +Z like the camera's
/// yaw, <see cref="Vector3Utils.FromYaw"/>), and the turn from a direction to another. GL-free.
/// </summary>
public static class TrackHeading
{
    /// <summary>How many directions there are.</summary>
    public const int Count = 16;

    /// <summary>The angle between two neighboring directions, in radians.</summary>
    public const float Step = MathF.Tau / Count;

    /// <summary>The yaw of direction <paramref name="index"/> (any integer; it wraps), in radians.</summary>
    public static float YawOf(int index) => Wrap(index) * Step;

    /// <summary>The direction nearest to <paramref name="yawRadians"/>.</summary>
    public static int Nearest(float yawRadians) => Wrap((int)MathF.Round(yawRadians / Step));

    /// <summary>The yaw nearest to <paramref name="yawRadians"/> among the sixteen.</summary>
    public static float Snap(float yawRadians) => YawOf(Nearest(yawRadians));

    /// <summary>The yaw nearest to <paramref name="yawRadians"/> among the sixteen, turned on by
    /// <paramref name="steps"/> of them.</summary>
    public static float Turned(float yawRadians, int steps) => YawOf(Nearest(yawRadians) + steps);

    /// <summary>The horizontal unit vector of a yaw in radians.</summary>
    public static Vector3 Horizontal(float yawRadians) => new(MathF.Cos(yawRadians), 0f, MathF.Sin(yawRadians));

    /// <summary>The yaw of a horizontal direction, in radians.</summary>
    public static float YawOf(Vector3 direction) => MathF.Atan2(direction.Z, direction.X);

    /// <summary>The signed turn from yaw <paramref name="from"/> to yaw <paramref name="to"/>, in (-pi, pi].</summary>
    public static float Turn(float from, float to)
    {
        var turn = (to - from) % MathF.Tau;
        if (turn > MathF.PI) turn -= MathF.Tau;
        if (turn <= -MathF.PI) turn += MathF.Tau;
        return turn;
    }

    private static int Wrap(int index) => ((index % Count) + Count) % Count;
}
