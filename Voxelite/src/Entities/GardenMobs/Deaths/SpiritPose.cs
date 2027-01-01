using System.Numerics;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.GardenMobs.Deaths;

/// <summary>
/// The pose of the Antlered One's spirit: one clip at one time crossfaded into another, the neck and the head turned
/// toward whoever it looks at.
/// </summary>
/// <param name="From">What it comes out of.</param>
/// <param name="To">What it goes into.</param>
/// <param name="Blend">How far, 0..1.</param>
/// <param name="Look">The yaw it turns its head by, in radians.</param>
internal readonly record struct SpiritPose(ClipPose From, ClipPose To, float Blend, float Look) : IBonePose
{
    // The neck takes part of the turn, the head the rest
    private const float NeckShare = 0.45f;

    /// <inheritdoc/>
    public AnimationClip.BoneTransform LocalTransform(string bone)
    {
        var a = From.LocalTransform(bone);
        var b = To.LocalTransform(bone);
        var turn = bone switch
        {
            "Neck" => Look * NeckShare,
            "Head" => Look * (1f - NeckShare),
            _ => 0f,
        };
        return new AnimationClip.BoneTransform(Vector3.Lerp(a.Translation, b.Translation, Blend),
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn) * Quaternion.Slerp(a.Rotation, b.Rotation, Blend),
            Vector3.Lerp(a.Scale, b.Scale, Blend));
    }
}
