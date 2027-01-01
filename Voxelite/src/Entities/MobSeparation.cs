using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Entities;

/// <summary>
/// The shared mob-to-mob body rule: living mobs whose body boxes overlap push each other apart
/// along the shallower horizontal overlap, so a pack can never collapse into one silhouette. A nudge
/// goes through the block sweep (<see cref="Mob.Nudge"/>), so it never shoves a body into a wall; a
/// dying mob, a boss and one that holds on to its perch (<see cref="Mob.HoldsOn"/>) are left alone, and two bodies only touch when every axis overlaps, so a
/// flyer above a walker is not pushed. Main thread only, in the authoritative simulation.
/// </summary>
internal static class MobSeparation
{
    /// <summary>How much overlap a resolved pair keeps: invisible on screen, but enough that
    /// <see cref="Slimes.SlimeMerge"/> still reads the bodies as touching.</summary>
    internal const float TouchOverlap = 0.001f;

    /// <summary>Resolves every overlapping pair of <paramref name="mobs"/> in place, leaving at most
    /// <see cref="TouchOverlap"/> between two bodies.</summary>
    /// <remarks>Pairs resolve in index order (i, then j &gt; i), a later pair seeing the earlier nudges. The
    /// bodies' centers and extents are copied into flat arrays first, so the O(n^2) pair test reads no virtual
    /// property; a resolved pair writes its two moved centers back, so every test sees the live positions.</remarks>
    public static void Separate(IReadOnlyList<Mob> mobs, ChunkManager chunks)
    {
        using var _ = TraceRecorder.Zone("mobs.separate");
        var count = mobs.Count;
        if (count < 2) return;
        var bodies = Bodies(count);
        for (var i = 0; i < count; i++)
        {
            var mob = mobs[i];
            bodies[i] = new Body(mob.Position, mob.BodyHalfExtent, mob.BodyHalfHeight, Pushes(mob));
        }

        for (var i = 0; i < count; i++)
        {
            if (!bodies[i].Pushes) continue;
            for (var j = i + 1; j < count; j++)
            {
                ref readonly var b = ref bodies[j];
                if (!b.Pushes || !TryPushOut(bodies[i], b, out var push, out var pushOut, out var reach)) continue;
                var mobA = mobs[i];
                var mobB = mobs[j];
                SeparatePair(mobA, mobB, push, pushOut, reach, chunks);
                bodies[i].Center = mobA.Position;
                bodies[j].Center = mobB.Position;
            }
        }
    }

    // One body's copy for the pair test: its live center and its extents
    private struct Body(Vector3 center, float halfExtent, float halfHeight, bool pushes)
    {
        public Vector3 Center = center;
        public readonly float HalfExtent = halfExtent;
        public readonly float HalfHeight = halfHeight;
        public readonly bool Pushes = pushes;
    }

    // Main thread in the game; per thread so parallel tests never share it
    [ThreadStatic] private static Body[]? _bodies;

    private static Body[] Bodies(int count)
    {
        if (_bodies == null || _bodies.Length < count) _bodies = new Body[Math.Max(count, (_bodies?.Length ?? 32) * 2)];
        return _bodies;
    }

    // Whether the pair overlaps on every axis by more than the touch it keeps, and if so the unit push that moves a
    // away from b along the shallower horizontal overlap, how far apart it must go and the pair's horizontal reach
    private static bool TryPushOut(in Body a, in Body b, out Vector3 push, out float pushOut, out float reach)
    {
        push = default;
        pushOut = 0f;
        reach = 0f;
        var delta = a.Center - b.Center;
        if (MathF.Abs(delta.Y) >= a.HalfHeight + b.HalfHeight) return false;
        reach = a.HalfExtent + b.HalfExtent;
        var overlapX = reach - MathF.Abs(delta.X);
        if (overlapX <= 0f) return false;
        var overlapZ = reach - MathF.Abs(delta.Z);
        if (overlapZ <= 0f) return false;

        var alongX = overlapX <= overlapZ;
        pushOut = MathF.Min(overlapX, overlapZ) - TouchOverlap;
        if (pushOut <= 0f) return false;
        var sign = (alongX ? delta.X : delta.Z) < 0f ? -1f : 1f;
        push = alongX ? new Vector3(sign, 0f, 0f) : new Vector3(0f, 0f, sign);
        return true;
    }

    // A dying body is already leaving, and a multi-part boss owns a footprint far larger than its
    // body box; shoving it out of a crowd would fight its own movement.
    private static bool Pushes(Mob mob) => !mob.IsDying && !mob.IsBoss && !mob.HoldsOn;

    private static void SeparatePair(Mob a, Mob b, Vector3 push, float pushOut, float reach, ChunkManager chunks)
    {
        a.Nudge(push * (pushOut * 0.5f), chunks);
        b.Nudge(-push * (pushOut * 0.5f), chunks);

        // One body may have been against a wall and taken less than its half, so the other takes
        // the remainder: one pass clears the overlap unless both are wedged.
        var alongX = push.X != 0f;
        var after = a.Position - b.Position;
        var remaining = reach - MathF.Abs(alongX ? after.X : after.Z) - TouchOverlap;
        if (remaining <= 0f) return;
        b.Nudge(-push * remaining, chunks);
        after = a.Position - b.Position;
        remaining = reach - MathF.Abs(alongX ? after.X : after.Z) - TouchOverlap;
        if (remaining > 0f) a.Nudge(push * remaining, chunks);
    }
}
