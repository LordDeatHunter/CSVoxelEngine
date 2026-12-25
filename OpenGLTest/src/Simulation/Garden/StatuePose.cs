using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Simulation.Garden;

/// <summary>
/// How a statue's figure is posed: its head turned and its arms anywhere between hanging (0) and held out with cupped hands
/// (1). Its sockets are dark, unlike a woken statue's.
/// </summary>
/// <param name="HeadYaw">Radians from the body, positive to its left.</param>
/// <param name="HeadPitch">Radians, positive looking up.</param>
/// <param name="Arms">0 hanging, 1 held out.</param>
public readonly record struct StatuePose(float HeadYaw, float HeadPitch, float Arms) : IBonePose
{
    // Degrees at arms held out: lifted a little forward and in, the elbows bent until the hands meet before the chest
    private const float ShoulderLift = 16f;
    private const float ShoulderIn = 26f;
    private const float ElbowBend = 78f;

    // Small enough to vanish inside the head; a zero scale would leave no inverse
    private const float Hidden = 0.001f;

    /// <summary>The point the held-out hands cup, from the figure's soles, in its own frame (facing -z).</summary>
    public static readonly Vector3 Hands = new(0f, 18f / 16f, -7.4f / 16f);

    /// <inheritdoc/>
    public AnimationClip.BoneTransform LocalTransform(string bone) => bone switch
    {
        "Head" => Turned(new Vector3(MathUtils.ToDegrees(HeadPitch), MathUtils.ToDegrees(HeadYaw), 0f)),
        "Eyes" => AnimationClip.BoneTransform.Identity with { Scale = new Vector3(Hidden) },
        "ArmR" => Turned(new Vector3(ShoulderLift, ShoulderIn, 0f) * Arms),
        "ArmL" => Turned(new Vector3(ShoulderLift, -ShoulderIn, 0f) * Arms),
        "ForearmR" or "ForearmL" => Turned(new Vector3(ElbowBend, 0f, 0f) * Arms),
        _ => AnimationClip.BoneTransform.Identity,
    };

    private static AnimationClip.BoneTransform Turned(Vector3 degrees) =>
        AnimationClip.BoneTransform.Identity with { Rotation = AnimationClip.RotationFromDegrees(degrees) };
}
