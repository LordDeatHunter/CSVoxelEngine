using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities.Posing;

namespace VoxelEngine.Entities.GardenMobs.Deaths;

/// <summary>
/// What comes out of the dead Antlered One, beside its body's own decay (<see cref="StagDecay"/>): the plants that open on
/// it, and its spirit, the same stag made of flakes of light, which gets up out of the body the way it went down, looks at
/// whoever watches and bounds away as it comes apart. Everything follows from the body's
/// <see cref="Mob.DeathAge"/>, so it is the same on the authoritative side and on a mirror, but for the head: each player sees
/// it look at them. Only ever a look, put on the body by the show and drawn with it. GL-free.
/// </summary>
internal sealed class StagAfterlife(AntleredOne body)
{
    private const float RunFrom = GardenDeathConfig.SpiritFrom + GardenDeathConfig.SpiritRiseSeconds
                                                               + GardenDeathConfig.SpiritLookSeconds;
    private const float BoundBlend = 0.2f;

    private readonly AnimationClip? _death = body.Animation.Find(RiggedMob.DeathClip);
    private readonly AnimationClip? _idle = body.Animation.Find(EntityAnimator.IdleClip);
    private readonly AnimationClip? _leap = body.Animation.Find(AntleredOne.ClipOf(AntlerMove.Leap));
    private Matrix4x4[] _pose = [];

    /// <summary>The plants on the body, set once it lies still.</summary>
    public IReadOnlyList<Sprig> Sprigs { get; set; } = [];

    /// <summary>The eye the spirit looks at.</summary>
    public Vector3 Viewer { get; set; }

    /// <summary>The yaw it bounds away along.</summary>
    public float RunYaw { get; set; } = body.Facing;

    private float Age => body.DeathAge;

    // The share of its run it has done, 0 while it stands
    private float Run => MathUtils.Clamp01((Age - RunFrom) / GardenDeathConfig.SpiritRunSeconds);

    /// <summary>Whether it is bounding away.</summary>
    public bool Runs => Age >= RunFrom && Run < 1f;

    /// <summary>Whether there is anything of it to see.</summary>
    public bool SpiritShows => Age >= GardenDeathConfig.SpiritFrom && Run < 1f;

    /// <summary>How much of it is there, 0..1: it comes out of nothing, stands as a stag of flakes and comes apart as it
    /// runs.</summary>
    public float Presence
    {
        get
        {
            if (!SpiritShows) return 0f;
            var since = Age - GardenDeathConfig.SpiritFrom;
            return MathUtils.SmoothStep(MathUtils.Clamp01(since / (GardenDeathConfig.SpiritRiseSeconds * 0.6f)))
                   * (1f - MathUtils.SmoothStep(0.25f, 1f, Run));
        }
    }

    /// <summary>Which of its flakes are gone.</summary>
    public BodyDecay SpiritDecay
    {
        get
        {
            var thin = GardenDeathConfig.SpiritThin + GardenDeathConfig.SpiritFlicker * MathF.Sin(Age * 6f);
            return BodyDecay.Scattered(MathUtils.Lerp(1f, thin, Presence),
                new Vector4(GardenDeathConfig.SpiritRimLinear, GardenDeathConfig.SpiritRimGlow));
        }
    }

    /// <summary>Where its hooves are.</summary>
    public Vector3 SpiritFeet
    {
        get
        {
            var run = Run;
            if (run <= 0f) return body.Feet;
            var bound = Bound(run);
            // It gathers speed, and the last bound carries it up off the floor
            var along = GardenDeathConfig.SpiritRunBlocks * run * (0.55f + 0.45f * run);
            var up = GardenDeathConfig.SpiritBoundHeight * 4f * bound * (1f - bound) + GardenDeathConfig.SpiritClimbBlocks * run * run;
            return body.Feet + Vector3.Transform(-Vector3.UnitZ, Matrix4x4.CreateRotationY(RunYaw)) * along + new Vector3(0f, up, 0f);
        }
    }

    // How far through its present bound it is, 0..1
    private static float Bound(float run) => run * GardenDeathConfig.SpiritBounds % 1f;

    /// <summary>The matrices of its parts now, in the order of <paramref name="skeleton"/>'s names.</summary>
    public ReadOnlySpan<Matrix4x4> PoseSpirit(RigSkeleton skeleton)
    {
        if (_pose.Length != skeleton.Names.Length) _pose = new Matrix4x4[skeleton.Names.Length];
        var turn = MathF.IEEERemainder(RunYaw - body.Facing, MathF.Tau)
                   * MathUtils.SmoothStep(RunFrom - GardenDeathConfig.SpiritTurnSeconds, RunFrom + 0.1f, Age);
        skeleton.Pose(PoseNow(), Matrix4x4.CreateRotationY(body.Facing + turn) * Matrix4x4.CreateTranslation(SpiritFeet), _pose);
        return _pose;
    }

    private SpiritPose PoseNow()
    {
        var since = Age - GardenDeathConfig.SpiritFrom;
        var standing = new ClipPose(_idle, _idle == null ? 0f : MathF.Max(since, 0f) % _idle.Length);
        if (Runs)
        {
            var bound = Bound(Run);
            var leaping = new ClipPose(_leap, MathUtils.Lerp(GardenDeathConfig.SpiritLeapFrom, GardenDeathConfig.SpiritLeapTo, bound));
            var before = Run * GardenDeathConfig.SpiritBounds < 1f ? standing : new ClipPose(_leap, GardenDeathConfig.SpiritLeapTo);
            return new SpiritPose(before, leaping, MathUtils.SmoothStep(MathUtils.Clamp01(bound / BoundBlend)), 0f);
        }

        // Up again by the way it went down
        var risen = MathUtils.SmoothStep(MathUtils.Clamp01(since / GardenDeathConfig.SpiritRiseSeconds));
        var rising = new ClipPose(_death, GardenDeathConfig.SpiritFallenAt * (1f - risen));
        return new SpiritPose(rising, standing, MathUtils.SmoothStep(0.85f, 1f, risen), LookYaw());
    }

    // Its head comes round once it stands and is turned back by the time it is off
    private float LookYaw()
    {
        var stands = GardenDeathConfig.SpiritFrom + GardenDeathConfig.SpiritRiseSeconds;
        var share = MathUtils.SmoothStep(stands - 0.3f, stands + 0.35f, Age)
                    * (1f - MathUtils.SmoothStep(RunFrom - GardenDeathConfig.SpiritTurnSeconds, RunFrom, Age));
        var to = Viewer - body.Feet;
        if (share <= 0f || to.X * to.X + to.Z * to.Z < 0.01f) return 0f;
        var off = MathF.IEEERemainder(MathF.Atan2(-to.X, -to.Z) - body.Facing, MathF.Tau);
        return Math.Clamp(off, -GardenDeathConfig.SpiritLookRadians, GardenDeathConfig.SpiritLookRadians) * share;
    }
}
