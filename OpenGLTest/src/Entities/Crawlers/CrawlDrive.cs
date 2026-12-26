using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.Crawlers;

/// <summary>
/// The crawl of a mob that walks on every surface (the <see cref="CrawlerMob"/>s, the giant centipede): its
/// <see cref="SurfaceCrawler"/> body aimed each frame at the chased target's chest or the wander point, helped
/// along when the chase stalls (<see cref="CrawlerNavigator"/>: a leap at the target when one is in reach, else a
/// path over the block faces). It stops short of what hurts it (<see cref="CrawlOrder.Harm"/>), plans round it to a
/// target, and makes for good ground when it stands in some. A dying crawler lets go of a wall or a ceiling; one on a
/// ceiling over its target lets go to land on it; a blow knocks it off whatever is not a floor. The owner keeps the position and the
/// velocity and hands them in by reference. Main thread only.
/// </summary>
/// <param name="halfExtent">Half the edge of the cube body.</param>
/// <param name="seesTarget">Whether the line from a point to a target's chest is clear (the owner's own, rationed
/// line-of-sight check), asked before a leap.</param>
/// <param name="maxTurnSpeed">The fastest the heading turns on a face, in radians a second (a long body that must
/// sweep round); unlimited by default.</param>
public sealed class CrawlDrive(float halfExtent, Func<Vector3, IMobTarget, ChunkManager, bool> seesTarget,
    float maxTurnSpeed = float.PositiveInfinity)
{
    private readonly CrawlerNavigator _navigator = new();
    private readonly HazardSteering _steering = new();
    private float _leapCooldown;
    private bool _acquired;

    /// <summary>The body: the face it holds and its heading there.</summary>
    public SurfaceCrawler Surface { get; } = new() { MaxTurnSpeed = maxTurnSpeed };

    /// <summary>The surface as a server sends it: <see cref="CrawlFrame.Airborne"/>, or the held face's index. With
    /// <see cref="Facing"/> it is the whole stance.</summary>
    public int SurfaceIndex => Surface.Attached ? CrawlFrame.IndexOf(Surface.Normal) : CrawlFrame.Airborne;

    /// <summary>The heading's angle on the held face, a mob's <see cref="Mob.Facing"/> (on a floor the usual yaw).</summary>
    public float Facing => CrawlFrame.AngleOf(Surface.Up, Surface.Heading);

    /// <summary>
    /// What a crawler's brain answers for a target still out of attack <paramref name="reach"/>: zero (wait) once
    /// the body at <paramref name="position"/> is inside the standoff share of it, which is where a target behind a
    /// thin wall leaves the crawler, else a unit move. The crawl itself aims at the target (<see cref="Step"/>);
    /// this only says "move".
    /// </summary>
    public static Vector3 Approach(Vector3 position, Vector3 toward, Vector3 eye, float reach)
    {
        if (CrawlerMob.ReachesChest(position, eye, reach * CrawlerConfig.StandoffShare)) return Vector3.Zero;
        return toward == Vector3.Zero ? Vector3.UnitY : toward;
    }

    /// <summary>Counts the leap's cooldown down by <paramref name="scaledDelta"/> (the frame time already slowed
    /// by a status effect).</summary>
    public void TickCooldowns(float scaledDelta) => _leapCooldown = MathF.Max(0f, _leapCooldown - scaledDelta);

    /// <summary>A client's mirror takes the surface a snapshot reports (<see cref="SurfaceIndex"/>) and the
    /// heading's angle on it.</summary>
    public void Mirror(int index, float facing)
    {
        var normal = CrawlFrame.NormalOf(index);
        Surface.Mirror(normal, CrawlFrame.HeadingOf(normal == Vector3.Zero ? Vector3.UnitY : normal, facing));
        _acquired = true;
    }

    /// <summary>
    /// Crawls one frame: toward the chased target's chest or the wander point along whatever surface the body
    /// holds, or holding still for no move. The first step takes hold of the nearest surface. Returns the speed of
    /// a landing made this frame (0 for none).
    /// </summary>
    public float Step(ref Vector3 position, ref Vector3 velocity, in CrawlOrder order, float deltaTime,
        ChunkManager chunks)
    {
        if (!_acquired)
        {
            _acquired = true;
            Surface.Acquire(position, halfExtent, order.Facing, chunks);
        }

        Vector3? goal = null;
        var speed = order.Speed;
        if (order.Dying)
        {
            if (Surface.Attached && !Surface.OnFloor) Surface.Detach();
        }
        else if (order.Move != Vector3.Zero)
        {
            var aim = order.Target != null
                ? Chase(position, ref velocity, order.Target, order.MeleeReach, order.Harm, deltaTime, chunks)
                : order.Wander ?? position;
            goal = Toward(position, aim);
            // A planned path keeps out of harm by itself; the straight way there may not
            if (goal is { } heading && !_navigator.Following && HarmAhead(position, heading, order.Harm, chunks))
                goal = order.Target != null ? WayRound(position, order.Target, order.MeleeReach, order.Harm, chunks) : null;
            // A stroll hands in a fraction of a unit move
            if (order.Target == null) speed *= MathF.Min(1f, order.Move.Length());
            var below = order.Target != null ? RealmMob.ChestOf(order.Target.Eye) - position : Vector3.Zero;
            if (Surface.OnCeiling && below.Y < 0f
                && below.X * below.X + below.Z * below.Z < CrawlerConfig.CeilingDropRadiusBlocks * CrawlerConfig.CeilingDropRadiusBlocks)
                Surface.Detach();
        }

        if (order.Target == null || order.Move == Vector3.Zero) _navigator.Reset();
        if (!order.Dying && LeavesHarm(position, order.Harm, deltaTime, chunks) is { } way) goal = way;

        return Surface.Step(ref position, ref velocity, goal, speed, halfExtent, deltaTime, chunks,
            mayGrab: !order.Dying);
    }

    // The first step of a path to the target round harm (out of the searches all mobs share), null (it holds) while
    // there is none
    private Vector3? WayRound(Vector3 position, IMobTarget target, float meleeReach, MobHarm harm, ChunkManager chunks)
    {
        if (!_navigator.MayPlan || chunks.HazardSearches is { } searches && !searches.TryTake()) return null;
        var chest = RealmMob.ChestOf(target.Eye);
        return _navigator.Plan(position, halfExtent, chest, meleeReach, Surface, chunks, harm)
            ? Toward(position, _navigator.Aim(position, halfExtent, chest, Surface, 0f, out _, out _))
            : null;
    }

    private static Vector3? Toward(Vector3 position, Vector3 aim)
    {
        var to = aim - position;
        return to.LengthSquared() > 1e-6f ? Vector3.Normalize(to) : null;
    }

    // Whether the next cell along the held face hurts, or the one the body would come to rest on past it (the lava of a
    // pool flush with the floor, a burning block). A body already in harm goes any way it likes.
    private bool HarmAhead(Vector3 position, Vector3 heading, MobHarm harm, ChunkManager chunks)
    {
        if (!harm.Any || !Surface.Attached) return false;
        var normal = Surface.Normal;
        var along = heading - normal * Vector3.Dot(heading, normal);
        if (along.LengthSquared() < 1e-4f) return false;
        var ahead = position + Vector3.Normalize(along) * (halfExtent + MobConfig.MobLedgeProbeBlocks);
        return (HarmProbe.HurtsAt(harm, ahead, chunks) || HarmProbe.HurtsAt(harm, ahead - normal, chunks))
               && !HarmProbe.HurtsAt(harm, position, chunks);
    }

    // The way out of harm the body lies in, null when it lies in none
    private Vector3? LeavesHarm(Vector3 position, MobHarm harm, float deltaTime, ChunkManager chunks)
    {
        if (!harm.Any) return null;
        var body = new HazardBody(position - new Vector3(0f, halfExtent, 0f), halfExtent, halfExtent * 2f, harm);
        var way = _steering.Steer(body, Vector3.Zero, Vector3.Zero, null, footed: true, committed: false, deltaTime, chunks);
        return way == Vector3.Zero ? null : way;
    }

    /// <summary>
    /// A blow that should throw the body <paramref name="direction"/> at <paramref name="speed"/>: on a wall or a
    /// ceiling it knocks the crawler loose (it lets go and falls with the shove) and this answers true; on a floor
    /// or in the air it answers false and the owner slides it like any walker.
    /// </summary>
    public bool KnockLoose(Vector3 direction, float speed, ref Vector3 velocity)
    {
        if (!Surface.Attached || Surface.OnFloor) return false;
        if (direction.LengthSquared() < 1e-6f) return true;
        Surface.Detach();
        velocity = Vector3.Normalize(direction) * speed;
        return true;
    }

    // The point the chase aims at this frame: the target's chest, or the next foothold of a path round what keeps it
    // from closing in. A stalled chase leaps when it can and plans a path when it cannot.
    private Vector3 Chase(Vector3 position, ref Vector3 velocity, IMobTarget target, float meleeReach, MobHarm harm,
        float deltaTime, ChunkManager chunks)
    {
        var chest = RealmMob.ChestOf(target.Eye);
        var aim = _navigator.Aim(position, halfExtent, chest, Surface, deltaTime, out var stalled, out var letGo);
        if (letGo) Surface.Detach();
        if (stalled && !TryLeap(position, ref velocity, target, harm, chunks)
            && _navigator.Plan(position, halfExtent, chest, meleeReach, Surface, chunks, harm))
            aim = _navigator.Aim(position, halfExtent, chest, Surface, 0f, out _, out _);
        return aim;
    }

    // A leap onto the target's feet: off its cooldown, from a held surface and away from it, the feet within leaping
    // distance in a clear line and not in harm, on an arc no faster than a leap may launch
    private bool TryLeap(Vector3 position, ref Vector3 velocity, IMobTarget target, MobHarm harm, ChunkManager chunks)
    {
        if (_leapCooldown > 0f || !Surface.Attached) return false;
        var landing = target.Eye - Vector3.UnitY * (Camera.EyeHeight - halfExtent);
        var distance = Vector3.Distance(position, landing);
        if (distance < CrawlerConfig.LeapMinBlocks || distance > CrawlerConfig.LeapMaxBlocks) return false;
        if (HarmProbe.HurtsAt(harm, landing, chunks)) return false;

        var launch = SurfaceCrawler.LeapVelocity(position, landing, CrawlerConfig.LeapHorizontalSpeed);
        if (launch.LengthSquared() > CrawlerConfig.LeapMaxSpeed * CrawlerConfig.LeapMaxSpeed
            || Vector3.Dot(launch, Surface.Normal) <= 0f || !seesTarget(position, target, chunks))
            return false;

        Surface.Detach();
        velocity = launch;
        _leapCooldown = CrawlerConfig.LeapCooldownSeconds;
        return true;
    }
}
