using System;
using System.Numerics;

namespace VoxelEngine.Core;

/// <summary>
/// The GL-free, state-free velocity steps every loose body shares: item drops, primed blocks, falling
/// blocks, thrown projectiles, goblins, slimes, flying mobs and mining debris. Each caller keeps its own test of
/// which point of its body is under the fluid surface and its own guards (grounded, landed,
/// sliding); only the steps and their numbers live here. The player is not a loose body: it keeps
/// its own gravity (<c>PlayerPhysics.Gravity</c>) and water rules. Main thread.
/// </summary>
internal static class BodyMotion
{
    /// <summary>Downward acceleration of every loose body, in blocks/s^2.</summary>
    internal const float Gravity = 28f;
    /// <summary>The velocity that lobs a body to a point <paramref name="offset"/> away in <paramref name="seconds"/>, under
    /// <see cref="Gravity"/> alone.</summary>
    internal static Vector3 Lob(Vector3 offset, float seconds) =>
        new(offset.X / seconds, offset.Y / seconds + 0.5f * Gravity * seconds, offset.Z / seconds);

    /// <summary>The fastest a loose body falls, in blocks/s (negative: down).</summary>
    internal const float TerminalVelocity = -30f;
    /// <summary>How fast friction scrubs the horizontal speed of a body resting on the ground, per second.</summary>
    internal const float GroundFriction = 8f;

    /// <summary>The speed a heavy body (a falling cube, primed blocks, a debris chip) settles to while it sinks, in blocks/s.</summary>
    internal const float SinkSpeed = -3f;
    /// <summary>Damp rate of a sinking body's vertical speed toward <see cref="SinkSpeed"/>.</summary>
    internal const float SinkDrag = 5f;
    /// <summary>Share of the impact a heavy body (primed blocks, a debris chip) bounces back up with.</summary>
    internal const float HeavyBounceDamping = 0.35f;
    /// <summary>The smallest impact, in blocks/s, a heavy body bounces from; a gentler one rests.</summary>
    internal const float HeavyBounceThreshold = 4f;

    /// <summary>The fastest a floating body rises or sinks toward the surface, in blocks/s.</summary>
    internal const float FloatSpeed = 1.5f;
    /// <summary>Rise speed per block a floating body's waterline is under the surface.</summary>
    internal const float BuoyancyStiffness = 3f;
    /// <summary>Damp rate of a floating body's vertical speed toward its rise.</summary>
    internal const float FloatDrag = 4f;
    /// <summary>How fast water scrubs a floating body's horizontal speed, per second.</summary>
    internal const float WaterFriction = 3f;

    /// <summary>The vertical speed after <paramref name="deltaTime"/> of falling under <see cref="Gravity"/>, capped at <see cref="TerminalVelocity"/>.</summary>
    internal static float Fall(float velocityY, float deltaTime) =>
        MathF.Max(velocityY - Gravity * deltaTime, TerminalVelocity);

    /// <summary>The vertical speed of a heavy body: <paramref name="submerged"/>, it eases toward <see cref="SinkSpeed"/> instead of floating; otherwise it falls (<see cref="Fall"/>).</summary>
    internal static float SinkOrFall(float velocityY, bool submerged, float deltaTime)
    {
        if (submerged)
            return MathUtils.Damp(velocityY, SinkSpeed, SinkDrag, deltaTime);
        return Fall(velocityY, deltaTime);
    }

    /// <summary>
    /// Buoyancy: instead of gravity, a floating body eases toward a rise proportional to how far its
    /// waterline <paramref name="lineY"/> (its bottom for one that lies on the water, higher for one that sits in it)
    /// is under <paramref name="surfaceY"/>, so it climbs, barely overshoots and bobs there. Vertical only; <see cref="DragInWater"/> is the horizontal half.
    /// </summary>
    internal static float FloatTowardSurface(float velocityY, float surfaceY, float lineY, float deltaTime)
    {
        var targetY = Math.Clamp((surfaceY - lineY) * BuoyancyStiffness, -FloatSpeed, FloatSpeed);
        return MathUtils.Damp(velocityY, targetY, FloatDrag, deltaTime);
    }

    /// <summary>Scrubs a floating body's horizontal speed by <see cref="WaterFriction"/>, harder in a thick fluid:
    /// divided by its <paramref name="swimSpeed"/> (<see cref="BlockType.SwimSpeedOf"/>, 1 in water).</summary>
    internal static void DragInWater(ref Vector3 velocity, float deltaTime, float swimSpeed = 1f)
    {
        var drag = MathF.Exp(-WaterFriction / MathF.Max(swimSpeed, 0.05f) * deltaTime);
        velocity.X *= drag;
        velocity.Z *= drag;
    }

    /// <summary>The upward speed a landing at <paramref name="impact"/> bounces back with: <paramref name="damping"/> of it from <paramref name="minImpact"/> up, none below it or when the water <paramref name="absorbed"/> the impact.</summary>
    internal static float Bounce(float impact, bool absorbed, float minImpact, float damping) =>
        !absorbed && impact >= minImpact ? impact * damping : 0f;

    /// <summary>
    /// A ball's velocity after its sweep stopped it on the hit axes: each of those turns back with
    /// <paramref name="restitution"/> of its speed (<see cref="Bounce"/>: an impact under
    /// <paramref name="minImpact"/> comes to rest on that axis), the others keep theirs.
    /// </summary>
    internal static Vector3 Rebound(Vector3 velocity, bool hitX, bool hitY, bool hitZ, float restitution, float minImpact)
    {
        if (hitX) velocity.X = -MathF.Sign(velocity.X) * Bounce(MathF.Abs(velocity.X), false, minImpact, restitution);
        if (hitY) velocity.Y = -MathF.Sign(velocity.Y) * Bounce(MathF.Abs(velocity.Y), false, minImpact, restitution);
        if (hitZ) velocity.Z = -MathF.Sign(velocity.Z) * Bounce(MathF.Abs(velocity.Z), false, minImpact, restitution);
        return velocity;
    }

    /// <summary>A flying body's velocity eased toward <paramref name="desired"/> on all three axes at
    /// <paramref name="rate"/> (<see cref="MathUtils.Damp"/>): no gravity and no friction, so a knock
    /// carries it off course for a moment before it steers back.</summary>
    internal static Vector3 Steer(Vector3 velocity, Vector3 desired, float rate, float deltaTime) =>
        new(MathUtils.Damp(velocity.X, desired.X, rate, deltaTime),
            MathUtils.Damp(velocity.Y, desired.Y, rate, deltaTime),
            MathUtils.Damp(velocity.Z, desired.Z, rate, deltaTime));

    /// <summary>Damps a resting body's horizontal speed by <see cref="GroundFriction"/>.</summary>
    internal static void DampOnGround(ref Vector3 velocity, float deltaTime)
    {
        var damp = MathF.Max(0f, 1f - GroundFriction * deltaTime);
        velocity.X *= damp;
        velocity.Z *= damp;
    }

    /// <summary><see cref="DampOnGround"/>, then stops a horizontal crawl under 0.01 blocks/s outright.</summary>
    internal static void ScrubOnGround(ref Vector3 velocity, float deltaTime)
    {
        DampOnGround(ref velocity, deltaTime);
        if (MathF.Abs(velocity.X) < 0.01f) velocity.X = 0f;
        if (MathF.Abs(velocity.Z) < 0.01f) velocity.Z = 0f;
    }
}
