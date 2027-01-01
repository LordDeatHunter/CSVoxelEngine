using System;
using System.Numerics;

namespace VoxelEngine.Player.Ledge;

/// <summary>
/// One caught ledge, GL-free: the wall's inward <see cref="Normal"/> (a horizontal axis, from the body into the wall),
/// the height of its top edge (<see cref="Top"/>) and the eye of the body hanging from it pressed against the wall
/// (<see cref="HangEye"/>). It also lays out the climb path from that hang: straight up until the feet clear the top
/// (<see cref="RiseEye"/>), then over the edge onto the top (<see cref="StandEye"/>). Progress along the path runs
/// 0 (hanging) to 1 (standing on top), by distance, so the body moves at one speed through both legs.
/// </summary>
public readonly record struct LedgeGrip(Vector3 Normal, float Top, Vector3 HangEye)
{
    // The feet clear the top by a hair at the end of the rise, so the move over the edge never scrapes it
    private const float TopClearance = 0.002f;

    /// <summary>How long the rise is, in blocks: the same for every ledge, since the hang sits at a fixed height under the
    /// top and the rise ends with the feet just over it.</summary>
    public const float RiseLength = Camera.EyeHeight + TopClearance - LedgeConfig.HangEyeAboveTop;

    /// <summary>How long the whole climb path is, in blocks.</summary>
    public const float PathLength = RiseLength + LedgeConfig.OverDistance;

    /// <summary>The share of the path the rise takes, 0..1: past it the body moves over the edge. The pose
    /// (<c>Posing.LedgeMotion</c>) splits the progress by it.</summary>
    public const float RiseShare = RiseLength / PathLength;

    /// <summary>The yaw (degrees, the camera's convention: forward is (cos, 0, sin)) the body faces the wall at.</summary>
    public float WallYaw => MathF.Round(MathF.Atan2(Normal.Z, Normal.X) * 180f / MathF.PI);

    /// <summary>The eye at the end of the rise: straight over the hang, the feet just over the top edge.</summary>
    public Vector3 RiseEye => HangEye with { Y = HangEye.Y + RiseLength };

    /// <summary>The eye standing on top: the rise's end moved over the edge by <see cref="LedgeConfig.OverDistance"/>.</summary>
    public Vector3 StandEye => RiseEye + Normal * LedgeConfig.OverDistance;

    /// <summary>How far over the edge the body is at <paramref name="progress"/> (0 all along the rise).</summary>
    public static float OverAt(float progress) => MathF.Max(0f, MathUtils.Clamp01(progress) * PathLength - RiseLength);

    /// <summary>The eye at <paramref name="progress"/> (0..1) along the climb path.</summary>
    public Vector3 EyeAt(float progress)
    {
        var along = MathUtils.Clamp01(progress) * PathLength;
        return along <= RiseLength
            ? HangEye with { Y = HangEye.Y + along }
            : RiseEye + Normal * MathF.Min(along - RiseLength, LedgeConfig.OverDistance);
    }
}
