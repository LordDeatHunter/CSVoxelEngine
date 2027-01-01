using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player.Grapple;

/// <summary>
/// A body hanging on a grappling hook's rope, GL-free: a real pendulum integrated at the fixed
/// <see cref="GrappleConfig.SubstepSeconds"/> step, so it swings the same at every frame rate. Each step gravity, the
/// push and a light air drag act on the velocity, the body moves axis by axis through the same collision the walk uses
/// (<see cref="BodyCollision.MoveOnAxis"/>, so a wall stops it and nothing pushes it into a block), and then the rope
/// acts: only when the hand is farther from the anchor than the rope is long, it pulls the body back onto the rope's
/// sphere and takes away the velocity that leads outward (slack is free, a rope never pushes). A reeling rope also
/// holds the body to its reel speed along the rope, so the pull is momentum the body keeps when it lets go, and it brakes
/// the body with the reel as the rope nears its shortest. At rest the step's
/// fall is undone by the rope each step, so a hanging body stays still.
/// </summary>
public static class GrappleSwing
{
    // How near its length a winding rope counts as taut, so float error never slackens the winch
    private const float WinchSlackBlocks = 0.05f;

    /// <summary>
    /// Moves a body hanging on a rope tied at <paramref name="anchor"/> through <paramref name="deltaTime"/> seconds.
    /// <paramref name="eye"/> and <paramref name="velocity"/> are read and written; <paramref name="ropeLength"/> limits the
    /// hand (<see cref="GrappleRules.Hand"/>), <paramref name="pullSpeed"/> is the reel's inward speed (0 for none) and
    /// <paramref name="push"/> an acceleration the body adds (WASD). While <paramref name="winch"/> (the reel winds) a taut rope
    /// holds the body's speed along it to exactly the pull. Returns whether the body came to rest on the ground.
    /// </summary>
    public static bool Step(ref Vector3 eye, ref Vector3 velocity, Vector3 anchor, float ropeLength, float pullSpeed,
        bool winch, Vector3 push, float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f) return false;
        var steps = Math.Max(1, (int)MathF.Ceiling(deltaTime / GrappleConfig.SubstepSeconds - 1e-3f));
        var h = deltaTime / steps;
        var pivot = GrappleRules.EyePivot(anchor);
        var grounded = false;
        for (var i = 0; i < steps; i++)
        {
            velocity.Y -= PlayerPhysics.Gravity * h;
            velocity += push * h;
            velocity *= 1f - GrappleConfig.SwingDrag * h;

            eye = MoveCollided(eye, velocity * h, chunks, out var hitX, out var hitY, out var hitZ);
            if (hitX) velocity.X = 0f;
            if (hitZ) velocity.Z = 0f;
            grounded = hitY && velocity.Y < 0f;
            if (hitY) velocity.Y = 0f;

            var outward = eye - pivot;
            var distance = outward.Length();
            if (distance < 1e-5f) continue;
            var normal = outward / distance;
            var radial = Vector3.Dot(velocity, normal);
            // A winding reel holds the body to its own speed along the rope, either way, so it arrives at the stop at rest
            if (winch && distance >= ropeLength - WinchSlackBlocks) velocity -= normal * (radial + pullSpeed);
            if (distance <= ropeLength) continue;
            eye = MoveCollided(eye, -normal * (distance - ropeLength), chunks, out _, out _, out _);
            radial = Vector3.Dot(velocity, normal);
            if (radial > -pullSpeed) velocity -= normal * (radial + pullSpeed);
        }
        return grounded;
    }

    // One move through the walk's collision, x then z then y, reporting which axes a block stopped
    private static Vector3 MoveCollided(Vector3 eye, Vector3 move, ChunkManager chunks, out bool hitX, out bool hitY,
        out bool hitZ)
    {
        eye = BodyCollision.MoveOnAxis(eye, move.X, 0, chunks, out hitX);
        eye = BodyCollision.MoveOnAxis(eye, move.Z, 2, chunks, out hitZ);
        return BodyCollision.MoveOnAxis(eye, move.Y, 1, chunks, out hitY);
    }

    /// <summary>
    /// The horizontal velocity of a body coasting on after it let go of a rope, one frame on: faster than its walk
    /// (<paramref name="wish"/>) the keys only push it by <see cref="GrappleConfig.SwingPushAcceleration"/> and the air
    /// drags it lightly, so the swing's momentum carries the body; at the walk's pace or slower the air steers it as it
    /// always does (<paramref name="airAccelRate"/>).
    /// </summary>
    public static Vector2 Coast(Vector2 velocity, Vector2 wish, float airAccelRate, float deltaTime)
    {
        if (velocity.Length() <= wish.Length() + 1e-3f)
            return new Vector2(MathUtils.Damp(velocity.X, wish.X, airAccelRate, deltaTime),
                MathUtils.Damp(velocity.Y, wish.Y, airAccelRate, deltaTime));
        var push = wish.LengthSquared() > 1e-6f ? Vector2.Normalize(wish) * GrappleConfig.SwingPushAcceleration : Vector2.Zero;
        return (velocity + push * deltaTime) * (1f - GrappleConfig.SwingDrag * deltaTime);
    }

    /// <summary>
    /// Holds a body that moved by other rules this frame (a walk on the ground, a swim) to the rope: past its length it is
    /// drawn back onto it through the collision, and the velocity leading outward is taken away. Returns the corrected
    /// eye; <paramref name="velocity"/> is read and written.
    /// </summary>
    public static Vector3 Tether(Vector3 eye, ref Vector3 velocity, Vector3 anchor, float ropeLength, ChunkManager chunks)
    {
        var pivot = GrappleRules.EyePivot(anchor);
        var outward = eye - pivot;
        var distance = outward.Length();
        if (distance <= ropeLength || distance < 1e-5f) return eye;
        var normal = outward / distance;
        var radial = Vector3.Dot(velocity, normal);
        if (radial > 0f) velocity -= normal * radial;
        return MoveCollided(eye, -normal * (distance - ropeLength), chunks, out _, out _, out _);
    }
}
