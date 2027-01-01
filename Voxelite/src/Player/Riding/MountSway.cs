using System;
using System.Collections.Concurrent;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Posing;
using VoxelEngine.Entities.Taming;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Player.Riding;

/// <summary>
/// How far a mount's seat moves off its rest place as the mount's body moves under its clips and body language: the seat
/// (each of <see cref="MountSpec.Seats"/>, measured on the model at rest) is carried by the animated <see cref="SeatPart"/> and the
/// mount's <see cref="RiggedMob.BodyEffect"/>, so a rider bobs, rocks and tips with a camel's stride or a dragonfly's
/// bank, and one who sits flat on a broad back (<see cref="RiderPose.Flat"/>) tips with it too. Only the look reads it (the rider's body and view): the ride itself, the server's judging and the wire keep the
/// seat at rest.
/// </summary>
internal static class MountSway
{
    /// <summary>The rig part the seat rides on.</summary>
    public const string SeatPart = "Torso";

    private static readonly ConcurrentDictionary<EntityType, PlayerRig> Rigs = new();

    /// <summary>The offset of seat <paramref name="seat"/> (0 the front) from its rest place on <paramref name="mount"/>
    /// this frame, in blocks; zero for a rig without a <see cref="SeatPart"/>.</summary>
    public static Vector3 SeatOffset(Animal mount, MountSpec spec, int seat = 0) => SeatOffset(mount, spec, seat, out _);

    /// <summary><see cref="SeatOffset(Animal, MountSpec, int)"/>, and how the seat is turned from its rest there
    /// (<paramref name="tilt"/>, in the world's axes).</summary>
    public static Vector3 SeatOffset(Animal mount, MountSpec spec, int seat, out Quaternion tilt)
    {
        tilt = Quaternion.Identity;
        var rig = Rigs.GetOrAdd(mount.Type, static type => PlayerRig.FromBbmodel(type.Model));
        if (!rig.Parts.ContainsKey(SeatPart)) return Vector3.Zero;
        var feet = mount.Feet;
        var root = Matrix4x4.CreateRotationY(mount.Facing) * Matrix4x4.CreateTranslation(feet);
        var restPart = RigPose.PartMatrix(default(RestPose), SeatPart, rig, root);
        if (!Matrix4x4.Invert(restPart, out var toPart)) return Vector3.Zero;
        var posed = RigPose.PartMatrix(mount.Animation, SeatPart, rig, root) * mount.BodyEffect(feet);
        if (Matrix4x4.Decompose(toPart * posed, out _, out var turned, out _)) tilt = turned;
        var rest = spec.Seats[Math.Clamp(seat, 0, spec.SeatCount - 1)];
        var point = Vector3.Transform(rest, root);
        return Vector3.Transform(Vector3.Transform(point, toPart), posed) - point;
    }

    // The model as it was built: no bone moved
    private readonly struct RestPose : IBonePose
    {
        public AnimationClip.BoneTransform LocalTransform(string bone) => AnimationClip.BoneTransform.Identity;
    }
}
