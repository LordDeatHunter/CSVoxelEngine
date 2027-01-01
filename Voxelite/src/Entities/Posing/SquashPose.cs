using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.Posing;

/// <summary>
/// A pose with one bone squashed on top of it: <paramref name="inner"/> (a mob's animator, every layer of it)
/// with <paramref name="bone"/> scaled by <paramref name="scale"/> and moved by <paramref name="shift"/> on top of
/// whatever the clips give it. The bones hanging from it follow where it goes (their pivots ride its scale) but
/// keep their own size and their own clips: every direct child except <paramref name="skin"/>, the one that is
/// part of the squashed shape, is scaled back by the inverse. A sky jellyfish's bell wobbles this way under a
/// landing while its tentacles go on trailing. GL-free and allocation-free.
/// </summary>
public readonly struct SquashPose<TPose>(TPose inner, PlayerRig rig, string bone, string skin, Vector3 scale,
    Vector3 shift) : IBonePose where TPose : IBonePose
{
    /// <inheritdoc />
    public AnimationClip.BoneTransform LocalTransform(string name)
    {
        var pose = inner.LocalTransform(name);
        if (name == bone) return pose with { Translation = pose.Translation + shift, Scale = pose.Scale * scale };
        if (name == skin || !rig.Parts.TryGetValue(name, out var part) || part.Parent != bone) return pose;
        return pose with { Scale = pose.Scale / scale };
    }
}
