using System;
using System.Numerics;
using VoxelEngine.Entities.Taming;
using Pose = VoxelEngine.Player.PlayerModel.Pose;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// A rider's seat over every other leg and arm pose: on a walker (the camel) astride, thighs forward and spread down
/// its sides, shins hanging, the body upright and both hands forward at the reins; on a flyer (the dragonfly) leaning
/// well forward over its neck, knees tucked up against its sides and the arms reaching down to it. The spread is
/// <see cref="LegSpread"/>, which <see cref="BodyPartMatrices"/> turns each thigh out by. It eases in and out with
/// <see cref="Blend"/>, so getting on and off is never a snap. The same pose shows in first person, the F5 views and on
/// a remote rider (<see cref="PlayerModel.SetRide"/>).
/// </summary>
internal sealed class RidePose
{
    private const float BlendRate = 9f;

    // Astride a walker
    private const float WalkHip = 0.75f;
    private const float WalkKnee = -0.95f;
    private const float WalkSpread = 0.62f;
    private const float WalkShoulder = 0.95f;
    private const float WalkElbow = 0.95f;
    private const float WalkTorso = -0.08f;

    // Leaning over a flyer
    private const float FlyHip = 1.25f;
    private const float FlyKnee = -1.75f;
    private const float FlySpread = 0.42f;
    private const float FlyShoulder = 1.15f;
    private const float FlyElbow = 0.55f;
    private const float FlyTorso = -0.5f;

    private MountKind? _target;
    private MountKind _shown;

    /// <summary>How far the seat shows, 0 on foot to 1 seated.</summary>
    public float Blend { get; private set; }

    /// <summary>How far each thigh turns out from the body's middle, in radians (0 on foot).</summary>
    public float LegSpread => Blend * (_shown == MountKind.Flying ? FlySpread : WalkSpread);

    /// <summary>The way the mount faces, in degrees (the camera's yaw convention): the seated body turns to it by
    /// <see cref="Blend"/> while the head stays free to look around.</summary>
    public float SeatYaw { get; private set; }

    /// <summary>How far the seat moved off its rest place with the mount's body (<see cref="Riding.MountSway"/>), in
    /// blocks; the drawn body moves with it by <see cref="Blend"/>.</summary>
    public Vector3 Sway { get; private set; }

    /// <summary>Sets the mount ridden (null on foot), the way it faces (<see cref="YawOf"/>) and its seat's
    /// <see cref="Sway"/>.</summary>
    public void Set(MountKind? kind, float seatYaw, Vector3 sway)
    {
        _target = kind;
        if (kind is not { } k) return;
        _shown = k;
        SeatYaw = seatYaw;
        Sway = sway;
    }

    /// <summary>A mob's facing (radians, <see cref="Entities.Mob.Facing"/>) as a body yaw in degrees.</summary>
    public static float YawOf(float facing) => -90f - MathUtils.ToDegrees(facing);

    /// <summary>Eases the seat in or out.</summary>
    public void Step(float deltaTime) =>
        Blend = MathUtils.Damp(Blend, _target.HasValue ? 1f : 0f, BlendRate, deltaTime);

    /// <summary>The seat laid over <paramref name="pose"/> by <see cref="Blend"/>.</summary>
    public Pose Apply(in Pose pose)
    {
        var b = Blend;
        if (b <= 0.001f) return pose;
        var fly = _shown == MountKind.Flying;
        var hip = fly ? FlyHip : WalkHip;
        var knee = fly ? FlyKnee : WalkKnee;
        var shoulder = fly ? FlyShoulder : WalkShoulder;
        var elbow = fly ? FlyElbow : WalkElbow;
        return new Pose(
            MathUtils.Lerp(pose.LeftHip, hip, b), MathUtils.Lerp(pose.RightHip, hip, b),
            MathUtils.Lerp(pose.LeftKnee, knee, b), MathUtils.Lerp(pose.RightKnee, knee, b),
            MathUtils.Lerp(pose.LeftShoulder, shoulder, b), MathUtils.Lerp(pose.RightShoulder, shoulder, b),
            MathUtils.Lerp(pose.LeftElbow, elbow, b), MathUtils.Lerp(pose.RightElbow, elbow, b),
            MathUtils.Lerp(pose.TorsoPitch, fly ? FlyTorso : WalkTorso, b),
            MathUtils.Lerp(pose.Bob, 0f, b));
    }
}
