using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;

namespace VoxelEngine.Whips;

/// <summary>Where a lash ends: on <paramref name="Mob"/> at <paramref name="Point"/>, or with no mob on the wall it met or at
/// its full range.</summary>
internal readonly record struct WhipEnd(Vector3 Point, Mob? Mob);

/// <summary>
/// Whom a whip's lash strikes, GL-free and one rule for the singleplayer blow, a client's prediction, the server and what
/// the watchers are shown: the nearest mob along the aim within the whip's range, found up to
/// <see cref="WhipConfig.AimMargin"/> beside its body, with nothing in the way. A block on the aim ends the lash, however
/// much of a mob shows past its edge.
/// </summary>
internal static class WhipAim
{
    /// <summary>Where the lash of <paramref name="weapon"/> from <paramref name="eye"/> along the unit
    /// <paramref name="direction"/> ends, at most <paramref name="range"/> blocks out.</summary>
    public static WhipEnd Find(IReadOnlyList<Mob> mobs, Vector3 eye, Vector3 direction, float range, ChunkManager chunks,
        Item? weapon)
    {
        var clear = BlockRaycaster.Raycast(eye, direction, range, 0f, stopAtRange: false, chunks, out _, out _, out _,
            out var wall, includeFluids: false, sightOnly: true) ? MathF.Min(wall, range) : range;
        var nearest = new WhipEnd(eye + direction * clear, null);
        var nearestAt = float.PositiveInfinity;
        Span<Vector3> points = stackalloc Vector3[Mob.MaxAimPoints];
        foreach (var mob in mobs)
        {
            if (!Combat.CanStrike(mob, weapon) || !mob.RayMeetsBody(eye, direction, clear, WhipConfig.AimMargin, out var at)
                || at >= nearestAt) continue;
            var count = mob.AimPoints(eye, direction, points);
            if (count == 0 && mob.IsAmbient) points[count++] = mob.Position;
            if (PointOn(mob, points[..count], eye, direction, clear, range, chunks) is not { } point) continue;
            nearest = new WhipEnd(point, mob);
            nearestAt = at;
        }
        return nearest;
    }

    // Where on the body the lash lands: the first of its aim points the eye sees within the range. The first counts too
    // when the crosshair itself rests on the body, whose middle may be behind a corner or just out of range
    private static Vector3? PointOn(Mob mob, ReadOnlySpan<Vector3> points, Vector3 eye, Vector3 direction, float clear,
        float range, ChunkManager chunks)
    {
        if (points.Length == 0) return null;
        if (mob.RayMeetsBody(eye, direction, clear, 0f, out _)) return points[0];
        foreach (var point in points)
            if (Vector3.Distance(eye, point) <= range && !BlockRaycaster.SegmentHitsBlock(eye, point, chunks))
                return point;
        return null;
    }
}
