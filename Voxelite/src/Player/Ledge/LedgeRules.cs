using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player.Ledge;

/// <summary>
/// The ledge-climb rules, GL-free and state-free, read from the live chunk map through the player-body collision rule
/// (<see cref="BodyCollision.BoxCollides"/>, so a slab or a stair counts by its real shape): where a body can catch a
/// ledge (<see cref="TryGrab"/>), whether it has the room to climb over it (<see cref="CanClimb"/>), whether a ledge
/// still holds it (<see cref="StillHolds"/>), and the server's check that a body reported on a ledge really is at one
/// (<see cref="HoldsBody"/>). The local physics (<see cref="LedgeClimb"/>) and the server's movement rules read the same
/// rules. Main thread only, like every read of the live chunk map.
/// </summary>
public static class LedgeRules
{
    // How far a probe box keeps clear of the body's own faces and of its edges, so a box flush with a block face does not
    // read that block's cell
    private const float Inset = 0.002f;
    // The steps the top edge is searched in (then refined by bisection)
    private const float SearchStep = 1f / 32f;
    // How deep under its top the edge must be solid to be held
    private const float EdgeDepth = 0.2f;
    // The sample spacing along the climb path when checking that the whole of it is free
    private const float PathSample = 0.05f;

    /// <summary>The four horizontal axes a wall faces, as inward normals.</summary>
    private static readonly Vector3[] Axes = [Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ];

    /// <summary>
    /// Whether a body with its eye at <paramref name="eye"/>, heading along <paramref name="heading"/> and moving up at
    /// <paramref name="verticalVelocity"/>, catches a ledge, and which: a wall within <see cref="LedgeConfig.GrabReachForward"/>
    /// of its face on the axis nearest its heading (within <see cref="LedgeConfig.GrabFacingDegrees"/>), whose top edge
    /// puts the hang eye (<see cref="LedgeConfig.HangEyeAboveTop"/> over it) between <see cref="LedgeConfig.GrabReachBelow"/>
    /// under and <see cref="LedgeConfig.GrabReachAbove"/> over the eye, with room for the hands over it and for the body
    /// at the hang. A rising body whose jump would carry its feet over the top by itself catches nothing: that is a jump
    /// onto it, not a grab.
    /// </summary>
    public static bool TryGrab(Vector3 eye, Vector3 heading, float verticalVelocity, ChunkManager chunks, out LedgeGrip grip)
    {
        grip = default;
        var flat = new Vector2(heading.X, heading.Z);
        if (flat.LengthSquared() < 1e-8f) return false;
        flat = Vector2.Normalize(flat);
        var normal = MathF.Abs(flat.X) >= MathF.Abs(flat.Y)
            ? new Vector3(MathF.Sign(flat.X), 0f, 0f)
            : new Vector3(0f, 0f, MathF.Sign(flat.Y));
        if (Vector2.Dot(flat, new Vector2(normal.X, normal.Z)) < MathF.Cos(MathUtils.ToRadians(LedgeConfig.GrabFacingDegrees)))
            return false;

        var hangAbove = LedgeConfig.HangEyeAboveTop;
        var high = eye.Y - hangAbove + LedgeConfig.GrabReachBelow;
        var low = eye.Y - hangAbove - LedgeConfig.GrabReachAbove;
        // Outward a grip's depth at a time, so the nearest wall is judged by its own edge and not by what stands behind it
        float? found = null;
        for (var reach = LedgeConfig.GripDepth; found == null; reach += LedgeConfig.GripDepth)
        {
            var capped = MathF.Min(reach, LedgeConfig.GrabReachForward);
            found = FindTop(eye, normal, capped, low, high, chunks);
            if (capped >= LedgeConfig.GrabReachForward) break;
        }
        if (found is not { } top) return false;

        // A jump that still carries the feet over the top lands on it by itself
        var feet = eye.Y - Camera.EyeHeight;
        if (verticalVelocity > 0f
            && feet + verticalVelocity * verticalVelocity / (2f * PlayerPhysics.Gravity) >= top)
            return false;

        // The body moves up or down onto the hang height, then forward against the wall; both moves must be free
        var hangY = top + hangAbove;
        var raised = BodyCollision.MoveOnAxis(eye, hangY - eye.Y, 1, chunks, out var blocked);
        if (blocked) return false;
        var axis = normal.X != 0f ? 0 : 2;
        var push = (LedgeConfig.GrabReachForward + 0.1f) * (normal.X + normal.Z);
        var pressed = BodyCollision.MoveOnAxis(raised, push, axis, chunks, out var touched);
        if (!touched) return false;
        grip = new LedgeGrip(normal, top, Flush(pressed, normal, chunks));
        return StillHolds(grip, chunks);
    }

    // The sweep stops a body up to one of its steps short of a wall: close the gap by bisection, so the hang is flush
    private static Vector3 Flush(Vector3 eye, Vector3 normal, ChunkManager chunks)
    {
        var free = 0f;
        var blocked = BoxSweep.StepSize;
        for (var i = 0; i < 10; i++)
        {
            var mid = (free + blocked) * 0.5f;
            if (BodyCollision.BodyCollides(eye + normal * mid, chunks)) blocked = mid;
            else free = mid;
        }
        return eye + normal * free;
    }

    /// <summary>
    /// Whether the body has the room to climb <paramref name="grip"/>: the body box is free all the way up the rise and
    /// over the edge until it stands on the top (<see cref="StandsAt"/>), at the path's end or where something on the
    /// top (a stair's riser) stops it short.
    /// </summary>
    public static bool CanClimb(in LedgeGrip grip, ChunkManager chunks)
    {
        const float length = LedgeGrip.PathLength;
        var samples = Math.Max(1, (int)MathF.Ceiling(length / PathSample));
        var lastFree = 0f;
        for (var i = 1; i <= samples; i++)
        {
            var progress = i / (float)samples;
            if (BodyCollision.BodyCollides(grip.EyeAt(progress), chunks))
                return StandsAt(grip, lastFree, chunks);
            lastFree = progress;
        }
        return StandsAt(grip, 1f, chunks);
    }

    /// <summary>Whether a climb of <paramref name="grip"/> may end at <paramref name="progress"/>: the body is over the
    /// edge by <see cref="LedgeConfig.MinOverDistance"/> or more and rests on the top there.</summary>
    public static bool StandsAt(in LedgeGrip grip, float progress, ChunkManager chunks) =>
        LedgeGrip.OverAt(progress) >= LedgeConfig.MinOverDistance - 1e-4f
        && BodyCollision.IsSupported(grip.EyeAt(progress), chunks);

    /// <summary>
    /// Whether <paramref name="grip"/>'s ledge is still there to hold: the edge in front of the hang is solid just under
    /// its top and free over it for the hands. A broken edge, or a block set over it, lets go.
    /// </summary>
    public static bool StillHolds(in LedgeGrip grip, ChunkManager chunks) =>
        FrontCollides(grip.HangEye, grip.Normal, LedgeConfig.GripDepth, grip.Top - EdgeDepth, grip.Top - Inset, chunks)
        && !FrontCollides(grip.HangEye, grip.Normal, LedgeConfig.GripDepth, grip.Top + Inset,
            grip.Top + LedgeConfig.HandClearance, chunks);

    /// <summary>
    /// The server's check of a body reported on a ledge: on one of the four axes, a held edge (<see cref="StillHolds"/>'s
    /// test) lies within <see cref="LedgeConfig.NetContactSlack"/> in front of the body's face, its top no higher than
    /// the hang (<see cref="LedgeConfig.HangEyeAboveTop"/> under the eye, with slack) and no lower than the feet are
    /// along the rise. A body pressed against a wall with no edge near its head, or out in the open, is on no ledge.
    /// </summary>
    public static bool HoldsBody(Vector3 eye, ChunkManager chunks) =>
        HoldsBodyAbove(eye, eye.Y - Camera.EyeHeight - LedgeConfig.NetTopSlack, chunks);

    /// <summary>
    /// <see cref="HoldsBody"/> at the hang only: the held top no further under the eye than a catch puts it
    /// (<see cref="LedgeConfig.HangEyeAboveTop"/> and <see cref="LedgeConfig.GrabReachAbove"/>). What ends a fall: a body
    /// standing beside a step is not hanging from it.
    /// </summary>
    public static bool HangsBody(Vector3 eye, ChunkManager chunks) =>
        HoldsBodyAbove(eye, eye.Y - LedgeConfig.HangEyeAboveTop - LedgeConfig.GrabReachAbove, chunks);

    // Whether a held edge in front of the body's face has its top between low and the hang's height
    private static bool HoldsBodyAbove(Vector3 eye, float low, ChunkManager chunks)
    {
        var high = eye.Y - LedgeConfig.HangEyeAboveTop + LedgeConfig.NetTopSlack;
        foreach (var normal in Axes)
        {
            // Once the body is partway over the top it stands on it (PlayerBodyProbe.Grounded), so only the hang and
            // the rise, with the edge in front of the face, are judged here
            if (FindTop(eye, normal, LedgeConfig.NetContactSlack, low, high, chunks) is not null)
                return true;
        }
        return false;
    }

    // The top of a held edge across the body's width in front of its face along normal, reaching forward reach, searched
    // from high down to low: the first slab of the search that collides, refined to the top of what it hit, with free
    // room over it for the hands
    private static float? FindTop(Vector3 eye, Vector3 normal, float reach, float low, float high, ChunkManager chunks)
    {
        if (FrontCollides(eye, normal, reach, high, high + LedgeConfig.HandClearance, chunks))
            return null;
        for (var y = high; y > low; y -= SearchStep)
        {
            var below = MathF.Max(low, y - SearchStep);
            if (!FrontCollides(eye, normal, reach, below, y, chunks)) continue;
            // The top lies between below and y: the highest t with something solid between t and y
            var solid = below;
            var free = y;
            for (var i = 0; i < 10; i++)
            {
                var mid = (solid + free) * 0.5f;
                if (FrontCollides(eye, normal, reach, mid, y, chunks)) solid = mid;
                else free = mid;
            }
            var top = free;
            if (!FrontCollides(eye, normal, reach, top - EdgeDepth, top - Inset, chunks)) return null;
            if (FrontCollides(eye, normal, reach, top + Inset, top + LedgeConfig.HandClearance, chunks)) return null;
            return top;
        }
        return null;
    }

    // Whether the box in front of the body's face along normal (from the face out by reach, across the body's width,
    // between heights low and high) overlaps anything that blocks the body
    private static bool FrontCollides(Vector3 eye, Vector3 normal, float reach, float low, float high, ChunkManager chunks)
    {
        if (high <= low) return false;
        const float radius = PlayerPhysics.PlayerRadius;
        var face = eye + normal * radius;
        var across = new Vector3(MathF.Abs(normal.Z), 0f, MathF.Abs(normal.X)) * (radius - Inset);
        var near = face + normal * Inset;
        var far = face + normal * reach;
        var min = Vector3.Min(near, far) - across;
        var max = Vector3.Max(near, far) + across;
        return BodyCollision.BoxCollides(min with { Y = low }, max with { Y = high }, chunks);
    }
}
