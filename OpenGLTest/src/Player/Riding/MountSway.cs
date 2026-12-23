using System.Collections.Concurrent;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Player.Riding;

/// <summary>
/// How far a mount's seat moves off its rest place as the mount's body moves under its clips and body language: the seat
/// (<see cref="MountSpec.Seat"/>, measured on the model at rest) is carried by the animated <see cref="SeatPart"/> and the
/// mount's <see cref="RiggedMob.BodyEffect"/>, so a rider bobs, rocks and tips with a camel's stride or a dragonfly's
/// bank. Only the look reads it (the rider's body and view): the ride itself, the server's judging and the wire keep the
/// seat at rest.
/// </summary>
internal static class MountSway
{
    /// <summary>The rig part the seat rides on.</summary>
    public const string SeatPart = "Torso";

    private static readonly ConcurrentDictionary<EntityType, PlayerRig> Rigs = new();

    /// <summary>The seat's offset from its rest place on <paramref name="mount"/> this frame, in blocks; zero for a
    /// rig without a <see cref="SeatPart"/>.</summary>
    public static Vector3 SeatOffset(Animal mount, MountSpec spec)
    {
        var rig = Rigs.GetOrAdd(mount.Type, static type => PlayerRig.FromBbmodel(type.Model));
        if (!rig.Parts.ContainsKey(SeatPart)) return Vector3.Zero;
        var feet = mount.Feet;
        var root = Matrix4x4.CreateRotationY(mount.Facing) * Matrix4x4.CreateTranslation(feet);
        var rest = RigPose.PartMatrix(default(RestPose), SeatPart, rig, root);
        if (!Matrix4x4.Invert(rest, out var toPart)) return Vector3.Zero;
        var posed = RigPose.PartMatrix(mount.Animation, SeatPart, rig, root) * mount.BodyEffect(feet);
        var seat = Vector3.Transform(spec.Seat, root);
        return Vector3.Transform(Vector3.Transform(seat, toPart), posed) - seat;
    }

    // The model as it was built: no bone moved
    private readonly struct RestPose : IBonePose
    {
        public AnimationClip.BoneTransform LocalTransform(string bone) => AnimationClip.BoneTransform.Identity;
    }
}
