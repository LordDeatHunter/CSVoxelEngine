using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;

namespace VoxelEngine.Whips;

/// <summary>Where a lash ends: on <paramref name="Mob"/>, its blow aimed at <paramref name="Point"/> of the body, or with no mob
/// on the wall it met or at its full range. <paramref name="Tip"/> is where its tip is drawn at the crack: on the skin of the
/// body it struck, under the aim when it met nothing, and never past the range.</summary>
internal readonly record struct WhipEnd(Vector3 Point, Mob? Mob, Vector3 Tip);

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
        var nearest = new WhipEnd(eye + direction * clear, null, eye + direction * clear);
        var nearestAt = float.PositiveInfinity;
        Span<Vector3> points = stackalloc Vector3[Mob.MaxAimPoints];
        foreach (var mob in mobs)
        {
            if (!Combat.CanStrike(mob, weapon) || !mob.RayMeetsBody(eye, direction, clear, WhipConfig.AimMargin, out var at)
                || at >= nearestAt) continue;
            var count = mob.AimPoints(eye, direction, points);
            if (count == 0 && mob.IsAmbient) points[count++] = mob.Position;
            if (PointOn(mob, points[..count], eye, direction, clear, range, chunks) is not { } point) continue;
            nearest = new WhipEnd(point, mob, SkinOf(mob, point, eye, direction, clear));
            nearestAt = at;
        }
        return nearest.Mob == null && clear >= range ? nearest with { Tip = Spent(eye, direction, range, chunks) } : nearest;
    }

    // Where a lash that met nothing is drawn to: as far out as it reaches, but sunk under the aim. Ending on the crosshair
    // it would seem to touch whatever stands behind there, however far out of range
    private static Vector3 Spent(Vector3 eye, Vector3 direction, float range, ChunkManager chunks)
    {
        var way = (direction * range - Vector3.UnitY * WhipConfig.MissSink).NormalizeSafeOr(direction, 1e-6f);
        return eye + way * (BlockRaycaster.Raycast(eye, way, range, 0f, stopAtRange: false, chunks, out _, out _, out _,
            out var wall, includeFluids: false, sightOnly: true) ? MathF.Min(wall, range) : range);
    }

    /// <summary>
    /// The unit way from <paramref name="eye"/> to what the crosshair rests on, for a view that leaves
    /// <paramref name="viewEye"/> along the unit <paramref name="view"/>: the first body or block it meets past the player,
    /// or where it gets out of <paramref name="range"/>. In first person that is the view itself. A shoulder camera looks
    /// past the head, so a lash sent along its own way would pass beside the mob under the crosshair.
    /// </summary>
    public static Vector3 WayTo(IReadOnlyList<Mob> mobs, Vector3 eye, Vector3 viewEye, Vector3 view, float range,
        ChunkManager chunks, Item? weapon)
    {
        var beside = viewEye - eye;
        if (beside.LengthSquared() < 1e-6f) return view;
        // From level with the head on to where the view leaves the ball of the whip's range about it
        var along = Vector3.Dot(beside, view);
        var level = MathF.Max(0f, -along);
        var most = MathF.Sqrt(MathF.Max(0f, range * range - beside.LengthSquared() + along * along)) - along - level;
        if (most <= 0f) return view;
        var from = viewEye + view * level;
        var reach = BlockRaycaster.Raycast(from, view, most, 0f, stopAtRange: false, chunks, out _, out _, out _,
            out var wall, includeFluids: false, sightOnly: true) ? MathF.Min(wall, most) : most;
        foreach (var mob in mobs)
            if (Combat.CanStrike(mob, weapon) && mob.RayMeetsBody(from, view, reach, 0f, out var at))
                reach = MathF.Min(reach, at);
        return (from + view * reach - eye).NormalizeSafeOr(view, 1e-6f);
    }

    // Where a lash sent at the point meets the body: under the crosshair when that rests on it
    private static Vector3 SkinOf(Mob mob, Vector3 point, Vector3 eye, Vector3 direction, float clear)
    {
        if (mob.RayMeetsBody(eye, direction, clear, 0f, out var at)) return eye + direction * at;
        var distance = Vector3.Distance(eye, point);
        var way = (point - eye).NormalizeSafeOr(direction, 1e-6f);
        return mob.RayMeetsBody(eye, way, distance, 0f, out at) ? eye + way * at : point;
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
