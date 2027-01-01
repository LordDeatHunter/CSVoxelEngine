using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Entities;

/// <summary>
/// One mob's interest in the targets round it, GL-free (main thread: it reads the live chunk map).
/// Every <see cref="MobConfig.MobSightCheckSeconds"/> it looks for the nearest noticed target with a clear line of
/// sight (<see cref="MobTargets.NearestSeen"/>, <see cref="BlockRaycaster.SegmentHitsBlock"/>) and holds that one: a
/// target behind a wall is never taken up, however near. A held target that drops out of sight is still chased for
/// <see cref="MobConfig.MobLoseInterestSeconds"/>, then forgotten until it is seen again.
/// While the mob chases nothing it is idle, and an idle mob far from
/// every target may despawn (<see cref="ShouldIdleDespawn"/>). <see cref="Mob.PickTarget"/> owns one.
/// </summary>
public sealed class MobInterest
{
    private IMobTarget? _target;
    private float _unseenSeconds;
    private float _sightTimer;
    private bool _sightBlocked;

    /// <summary>Seconds the mob has chased nothing in a row.</summary>
    public float IdleSeconds { get; private set; }

    /// <summary>
    /// Advances the interest by <paramref name="deltaTime"/> for a mob at <paramref name="position"/> that notices
    /// within <paramref name="noticeRadius"/> and looks from <paramref name="sightOrigin"/>. Returns the index into
    /// <paramref name="targets"/> of the one it chases this frame, or -1.
    /// </summary>
    public int Update(IReadOnlyList<IMobTarget> targets, Vector3 position, float noticeRadius, Vector3 sightOrigin,
        float deltaTime, ChunkManager chunks)
    {
        if (MobTargets.Nearest(targets, position, noticeRadius) < 0)
        {
            // Whoever comes near next is looked for that very frame
            _sightTimer = 0f;
            return Forget(deltaTime);
        }

        _sightTimer -= deltaTime;
        if (_sightTimer <= 0f)
        {
            _sightTimer = MobConfig.MobSightCheckSeconds;
            var seen = MobTargets.NearestSeen(targets, position, noticeRadius, sightOrigin, chunks);
            _sightBlocked = seen < 0;
            if (seen >= 0) _target = targets[seen];
        }

        var held = HeldIndex(targets, position, noticeRadius);
        if (held < 0) return Forget(deltaTime);
        _unseenSeconds = _sightBlocked ? _unseenSeconds + deltaTime : 0f;
        if (_unseenSeconds >= MobConfig.MobLoseInterestSeconds) return Forget(deltaTime);

        IdleSeconds = 0f;
        return held;
    }

    /// <summary>Counts <paramref name="deltaTime"/> as idle: for a mob whose manager hands it no target at all this
    /// frame, so <see cref="Update"/> never runs.</summary>
    public void NoteIdle(float deltaTime) => IdleSeconds += deltaTime;

    private int Forget(float deltaTime)
    {
        _target = null;
        _unseenSeconds = 0f;
        NoteIdle(deltaTime);
        return -1;
    }

    // Where the held target stands among the targets, or -1 once it left, died or got out of the mob's notice
    private int HeldIndex(IReadOnlyList<IMobTarget> targets, Vector3 position, float noticeRadius)
    {
        if (_target == null) return -1;
        for (var i = 0; i < targets.Count; i++)
            if (ReferenceEquals(targets[i], _target))
                return MobTargets.Notices(_target, position, noticeRadius) ? i : -1;
        return -1;
    }

    /// <summary>Whether a mob idle for <paramref name="idleSeconds"/> whose nearest target is
    /// <paramref name="minDistanceSquared"/> away (in 3D, squared) despawns: idle for at least
    /// <see cref="MobConfig.MobIdleDespawnSeconds"/> and farther than
    /// <see cref="MobConfig.MobIdleDespawnMinDistanceBlocks"/> from every target.</summary>
    public static bool ShouldIdleDespawn(float idleSeconds, float minDistanceSquared) =>
        idleSeconds >= MobConfig.MobIdleDespawnSeconds
        && minDistanceSquared > MobConfig.MobIdleDespawnMinDistanceBlocks
            * MobConfig.MobIdleDespawnMinDistanceBlocks;

    /// <summary>A wander goal around <paramref name="origin"/> for an <paramref name="angleRoll"/> and a
    /// <paramref name="radiusRoll"/> in [0, 1): a heading and a distance between
    /// <see cref="MobConfig.MobWanderMinRadiusBlocks"/> and
    /// <see cref="MobConfig.MobWanderMaxRadiusBlocks"/>, at the origin's height.</summary>
    public static Vector3 WanderPoint(Vector3 origin, float angleRoll, float radiusRoll)
    {
        var angle = angleRoll * MathF.Tau;
        var radius = MathUtils.Lerp(MobConfig.MobWanderMinRadiusBlocks,
            MobConfig.MobWanderMaxRadiusBlocks, MathUtils.Clamp01(radiusRoll));
        return new Vector3(origin.X + MathF.Cos(angle) * radius, origin.Y, origin.Z + MathF.Sin(angle) * radius);
    }

    /// <summary>A flyer's wander goal: <see cref="WanderPoint"/> lifted or lowered by up to
    /// <see cref="MobConfig.MobFlightWanderRiseBlocks"/> for a <paramref name="heightRoll"/> in [0, 1).</summary>
    public static Vector3 FlyingWanderPoint(Vector3 origin, float angleRoll, float radiusRoll, float heightRoll)
    {
        var point = WanderPoint(origin, angleRoll, radiusRoll);
        point.Y += MathUtils.Lerp(-MobConfig.MobFlightWanderRiseBlocks, MobConfig.MobFlightWanderRiseBlocks,
            MathUtils.Clamp01(heightRoll));
        return point;
    }
}
