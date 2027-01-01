using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;
using VoxelEngine.Player;

namespace VoxelEngine.Entities;

/// <summary>
/// GL-free rules the mob managers share for choosing and touching their <see cref="IMobTarget"/>s:
/// which target a mob chases, how far its nearest target is (despawn), and whether a mob's body
/// touches a player's body box.
/// </summary>
public static class MobTargets
{
    /// <summary>
    /// Whether a mob body centered at <paramref name="mobCenter"/> can land a melee swing of
    /// <paramref name="reach"/> blocks on a player whose eye is at <paramref name="eye"/>: horizontally
    /// within the reach and roughly level with the player's body center.
    /// </summary>
    public static bool InMeleeReach(Vector3 mobCenter, Vector3 eye, float reach)
    {
        var dx = eye.X - mobCenter.X;
        var dz = eye.Z - mobCenter.Z;
        if (dx * dx + dz * dz > reach * reach) return false;
        return MathF.Abs(mobCenter.Y - (eye.Y - Camera.EyeHeight * 0.5f)) <= 1.5f;
    }

    /// <summary>
    /// Whether no block stands between a mob body centered at <paramref name="mobCenter"/> and the chest of a player
    /// whose eye is at <paramref name="eye"/> (<see cref="BlockRaycaster.SegmentHitsBlock"/>), so a melee blow in reach
    /// never lands through a wall or the corner where two blocks meet diagonally.
    /// </summary>
    public static bool MeleeLineClear(Vector3 mobCenter, Vector3 eye, ChunkManager chunks) =>
        !BlockRaycaster.SegmentHitsBlock(mobCenter, RealmMob.ChestOf(eye), chunks);

    /// <summary>
    /// Whether a ground shockwave from a mob standing at <paramref name="feet"/> reaches a player whose eye is at
    /// <paramref name="eye"/>: within <paramref name="radius"/> blocks horizontally, the player's feet within
    /// <paramref name="height"/> blocks of the mob's (a cloud golem's slam, the Skeleton King's).
    /// </summary>
    public static bool InShockwave(Vector3 feet, Vector3 eye, float radius, float height)
    {
        var dx = eye.X - feet.X;
        var dz = eye.Z - feet.Z;
        if (dx * dx + dz * dz > radius * radius) return false;
        return MathF.Abs(eye.Y - Camera.EyeHeight - feet.Y) <= height;
    }

    /// <summary>
    /// The point a missile's hit counts as coming from, for the shove and for a guard's front cone: back along its
    /// flight (<paramref name="velocity"/>) from the eye of the target it touched, so a guard judges the way it flew
    /// rather than which side of the body it happened to touch. A missile with no horizontal travel (dropping straight
    /// down) comes from where it is, <paramref name="position"/>.
    /// </summary>
    public static Vector3 MissileSource(Vector3 eye, Vector3 position, Vector3 velocity)
    {
        var travel = new Vector3(velocity.X, 0f, velocity.Z);
        return travel.LengthSquared() < 1e-6f ? position : eye - Vector3.Normalize(travel);
    }

    /// <summary>
    /// Whether an entity cube at <paramref name="center"/> with the given half extent touches the
    /// body box of a player whose eye is at <paramref name="eye"/>. Bodies only touch when they
    /// genuinely overlap: a face flush against the body does not count.
    /// </summary>
    public static bool BodyTouches(Vector3 eye, Vector3 center, float halfExtent)
    {
        var min = new Vector3(
            eye.X - PlayerPhysics.PlayerRadius,
            eye.Y - Camera.EyeHeight,
            eye.Z - PlayerPhysics.PlayerRadius);
        var max = new Vector3(
            eye.X + PlayerPhysics.PlayerRadius,
            eye.Y - Camera.EyeHeight + PlayerPhysics.PlayerHeight,
            eye.Z + PlayerPhysics.PlayerRadius);
        var eMin = center - new Vector3(halfExtent);
        var eMax = center + new Vector3(halfExtent);

        return min.X < eMax.X && max.X > eMin.X
            && min.Y < eMax.Y && max.Y > eMin.Y
            && min.Z < eMax.Z && max.Z > eMin.Z;
    }

    /// <summary>
    /// Whether <paramref name="target"/> steps on a small body on the ground whose center is <paramref name="center"/>
    /// and half height <paramref name="halfHeight"/>: its feet's footprint lies over that center, at the body's
    /// height (within <see cref="WildlifeConfig.CritterSquashSlackBlocks"/>), while it moves at
    /// <see cref="WildlifeConfig.CritterSquashMinSpeed"/> or faster over the ground or comes down that fast. Never
    /// one that sneaks (a careful step), flies or is dead, nor one standing still while the body walks under it.
    /// </summary>
    public static bool StepsOn(IMobTarget target, Vector3 center, float halfHeight)
    {
        if (target.IsSneaking || target.IsFlying || target.IsDead) return false;
        var eye = target.Eye;
        if (MathF.Abs(center.X - eye.X) > PlayerPhysics.PlayerRadius
            || MathF.Abs(center.Z - eye.Z) > PlayerPhysics.PlayerRadius)
            return false;
        if (MathF.Abs(center.Y - (eye.Y - Camera.EyeHeight)) > halfHeight + WildlifeConfig.CritterSquashSlackBlocks)
            return false;

        var velocity = target.Velocity;
        var speed = WildlifeConfig.CritterSquashMinSpeed;
        return velocity.X * velocity.X + velocity.Z * velocity.Z >= speed * speed || velocity.Y <= -speed;
    }

    /// <summary>
    /// How far, horizontally, a mob notices <paramref name="target"/> from: its kind's
    /// <paramref name="noticeRadius"/> (<see cref="MobConfig.MobNoticeRadiusBlocks"/> unless the kind says
    /// otherwise), times <see cref="MobConfig.MobSneakNoticeFactor"/> while the target sneaks and times its status
    /// effects' notice factor (a self cast that hides it).
    /// </summary>
    public static float NoticeRadius(IMobTarget target, float noticeRadius = MobConfig.MobNoticeRadiusBlocks) =>
        noticeRadius * (target.IsSneaking ? MobConfig.MobSneakNoticeFactor : 1f)
                     * (target.Effects?.Ward.NoticeFactor ?? 1f);

    /// <summary>Whether a mob at <paramref name="position"/> notices <paramref name="target"/>: it lives, watches no
    /// scene and stands horizontally within its <see cref="NoticeRadius"/> (shorter while it sneaks).</summary>
    public static bool Notices(IMobTarget target, Vector3 position, float noticeRadius)
    {
        var notice = NoticeRadius(target, noticeRadius);
        return !target.IsDead && !target.InScene && HorizontalDistanceSquared(target.Eye, position) <= notice * notice;
    }

    /// <summary>
    /// Index of the target a mob at <paramref name="position"/> takes notice of: the horizontally nearest
    /// one that is not immune, else (every target immune) the nearest immune one, so mobs still
    /// face a lone hovering camera; -1 when it <see cref="Notices"/> none.
    /// </summary>
    public static int Nearest(IReadOnlyList<IMobTarget> targets, Vector3 position,
        float noticeRadius = MobConfig.MobNoticeRadiusBlocks) => Pick(targets, position, noticeRadius, null);

    /// <summary><see cref="Nearest"/> among the targets whose eye no block hides from <paramref name="sightOrigin"/>
    /// (<see cref="BlockRaycaster.SegmentHitsBlock"/>); -1 when the mob sees none it notices.</summary>
    public static int NearestSeen(IReadOnlyList<IMobTarget> targets, Vector3 position, float noticeRadius,
        Vector3 sightOrigin, ChunkManager chunks) => Pick(targets, position, noticeRadius, (sightOrigin, chunks));

    private static int Pick(IReadOnlyList<IMobTarget> targets, Vector3 position, float noticeRadius,
        (Vector3 Origin, ChunkManager Chunks)? sight)
    {
        var best = -1;
        var bestImmune = -1;
        var bestSquared = float.PositiveInfinity;
        var bestImmuneSquared = float.PositiveInfinity;

        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (!Notices(target, position, noticeRadius)) continue;
            var squared = HorizontalDistanceSquared(target.Eye, position);
            if (squared >= (target.IsImmune ? bestImmuneSquared : bestSquared)) continue;
            // The line is walked only for one that would be picked
            if (sight is { } look && BlockRaycaster.SegmentHitsBlock(look.Origin, target.Eye, look.Chunks)) continue;
            if (target.IsImmune)
            {
                bestImmuneSquared = squared;
                bestImmune = i;
            }
            else
            {
                bestSquared = squared;
                best = i;
            }
        }

        return best >= 0 ? best : bestImmune;
    }

    /// <summary>
    /// Whether no target keeps a mob at <paramref name="position"/> in play, so it fades out: every one is
    /// farther than <paramref name="despawnRadius"/> horizontally, or has left it behind (it moves at
    /// <see cref="MobConfig.MobSpawnAheadMinSpeed"/> or faster, and the mob lies more than
    /// <see cref="MobConfig.MobLeftBehindBlocks"/> away in the third of the circle behind its heading). True with
    /// no targets at all; the managers only ask while somebody is in play.
    /// </summary>
    public static bool OutOfPlay(IReadOnlyList<IMobTarget> targets, Vector3 position, float despawnRadius)
    {
        for (var i = 0; i < targets.Count; i++)
        {
            var eye = targets[i].Eye;
            var dx = position.X - eye.X;
            var dz = position.Z - eye.Z;
            var squared = dx * dx + dz * dz;
            if (squared > despawnRadius * despawnRadius) continue;
            if (!LeftBehind(targets[i].Velocity, dx, dz, squared)) return false;
        }

        return true;
    }

    // Whether a target moving at velocity has left behind a mob (dx, dz) away from it: far enough, and
    // more than 120 degrees off its heading (the cosine of the angle between them under -0.5)
    private static bool LeftBehind(Vector3 velocity, float dx, float dz, float squared)
    {
        if (squared <= MobConfig.MobLeftBehindBlocks * MobConfig.MobLeftBehindBlocks) return false;
        var speedSquared = velocity.X * velocity.X + velocity.Z * velocity.Z;
        if (speedSquared < MobConfig.MobSpawnAheadMinSpeed * MobConfig.MobSpawnAheadMinSpeed) return false;
        return dx * velocity.X + dz * velocity.Z < -0.5f * MathF.Sqrt(squared * speedSquared);
    }

    /// <summary>The squared horizontal distance from <paramref name="position"/> to the nearest
    /// target, immune or not; <see cref="float.PositiveInfinity"/> when there are none.</summary>
    public static float MinHorizontalDistanceSquared(IReadOnlyList<IMobTarget> targets, Vector3 position)
    {
        var min = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
        {
            var squared = HorizontalDistanceSquared(targets[i].Eye, position);
            if (squared < min) min = squared;
        }

        return min;
    }

    /// <summary><see cref="MinHorizontalDistanceSquared"/> in 3D, so a mob in a cave far under a target counts as far
    /// from it.</summary>
    public static float MinDistanceSquared(IReadOnlyList<IMobTarget> targets, Vector3 position)
    {
        var min = float.PositiveInfinity;
        for (var i = 0; i < targets.Count; i++)
            min = MathF.Min(min, Vector3.DistanceSquared(targets[i].Eye, position));
        return min;
    }

    private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }
}
