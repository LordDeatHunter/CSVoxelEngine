using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Entities.GardenMobs;

/// <summary>
/// The hall a garden boss fights in, as plain data (GL-free): a rectangle of flat floor under a ceiling, with pillars. The
/// dungeon hands one over with the boss it raises; a boss placed by hand gets the one its surroundings make
/// (<see cref="GardenArenaSurvey"/>). Points on the ground plane are (x, z).
/// </summary>
/// <param name="Floor">The middle of the hall, its Y on top of the floor blocks (where feet stand).</param>
/// <param name="HalfX">From the middle to the walls' faces along x.</param>
/// <param name="HalfZ">From the middle to the walls' faces along z.</param>
/// <param name="CeilingRow">The y of the ceiling's lowest block row: a boulder comes loose under it.</param>
/// <param name="Pillars">The pillars' footprints, inside the walls.</param>
public readonly record struct GardenArena(Vector3 Floor, float HalfX, float HalfZ, int CeilingRow,
    IReadOnlyList<GardenPillar> Pillars)
{
    // A step along a wall or a doorway still counts as the hall; so does a drop into a dug hole
    private const float WallSlack = 1f;
    private const float FloorSlack = 3f;

    /// <summary>The middle on the ground plane.</summary>
    public Vector2 Center => new(Floor.X, Floor.Z);

    /// <summary>The room between the floor and the ceiling, in blocks.</summary>
    public float Height => MathF.Max(1f, CeilingRow - Floor.Y);

    /// <summary>Whether <paramref name="point"/> is in the hall: between its walls, its floor and its ceiling.</summary>
    public bool Contains(Vector3 point) =>
        MathF.Abs(point.X - Floor.X) <= HalfX + WallSlack && MathF.Abs(point.Z - Floor.Z) <= HalfZ + WallSlack
        && point.Y >= Floor.Y - FloorSlack && point.Y <= CeilingRow + WallSlack;

    /// <summary>The point of the floor under or over a ground-plane <paramref name="point"/>.</summary>
    public Vector3 OnFloor(Vector2 point) => new(point.X, Floor.Y, point.Y);

    /// <summary>Whether a body reaching <paramref name="clearance"/> around <paramref name="point"/> stands on open floor:
    /// clear of the walls and of every pillar.</summary>
    public bool IsOpen(Vector2 point, float clearance)
    {
        if (MathF.Abs(point.X - Floor.X) > HalfX - clearance || MathF.Abs(point.Y - Floor.Z) > HalfZ - clearance) return false;
        foreach (var pillar in Pillars)
            if (pillar.Holds(point, clearance)) return false;
        return true;
    }

    /// <summary><paramref name="point"/>, moved the shortest way back onto open floor when it is not on it.</summary>
    public Vector2 Clamp(Vector2 point, float clearance)
    {
        point = Between(point, clearance);
        foreach (var pillar in Pillars)
        {
            if (!pillar.Holds(point, clearance)) continue;
            var left = point.X - (pillar.Min.X - clearance);
            var right = pillar.Max.X + clearance - point.X;
            var near = point.Y - (pillar.Min.Y - clearance);
            var far = pillar.Max.Y + clearance - point.Y;
            var least = MathF.Min(MathF.Min(left, right), MathF.Min(near, far));
            if (least == left) point.X -= left;
            else if (least == right) point.X += right;
            else if (least == near) point.Y -= near;
            else point.Y += far;
            point = Between(point, clearance);
        }
        return point;
    }

    private Vector2 Between(Vector2 point, float clearance)
    {
        var x = MathF.Max(0f, HalfX - clearance);
        var z = MathF.Max(0f, HalfZ - clearance);
        return new Vector2(Math.Clamp(point.X, Floor.X - x, Floor.X + x), Math.Clamp(point.Y, Floor.Z - z, Floor.Z + z));
    }

    /// <summary>
    /// How far a body reaching <paramref name="clearance"/> around itself gets from <paramref name="from"/> along the unit
    /// <paramref name="heading"/>, at most <paramref name="length"/>; <paramref name="stopped"/> says a pillar or a wall
    /// ended it sooner.
    /// </summary>
    public float Run(Vector2 from, Vector2 heading, float length, float clearance, out bool stopped)
    {
        var free = MathF.Min(ToWall(from.X - Floor.X, heading.X, HalfX - clearance),
            ToWall(from.Y - Floor.Z, heading.Y, HalfZ - clearance));
        foreach (var pillar in Pillars)
            free = MathF.Min(free, ToPillar(from, heading, pillar, clearance));
        stopped = free < length;
        return Math.Clamp(free, 0f, length);
    }

    private static float ToWall(float at, float heading, float half)
    {
        if (MathF.Abs(heading) < 1e-5f) return float.PositiveInfinity;
        return MathF.Max(0f, ((heading > 0f ? half : -half) - at) / heading);
    }

    // The slab test against the pillar grown by the clearance; a start inside that is free to leave, and stopped at once
    // when it heads for the stone itself
    private static float ToPillar(Vector2 from, Vector2 heading, in GardenPillar pillar, float clearance)
    {
        if (pillar.Holds(from, clearance))
            return clearance > 0.5f && float.IsFinite(ToPillar(from, heading, pillar, clearance * 0.5f))
                ? 0f
                : float.PositiveInfinity;
        var enter = 0f;
        var leave = float.PositiveInfinity;
        for (var axis = 0; axis < 2; axis++)
        {
            var (at, step, low, high) = axis == 0
                ? (from.X, heading.X, pillar.Min.X - clearance, pillar.Max.X + clearance)
                : (from.Y, heading.Y, pillar.Min.Y - clearance, pillar.Max.Y + clearance);
            if (MathF.Abs(step) < 1e-5f)
            {
                if (at <= low || at >= high) return float.PositiveInfinity;
                continue;
            }
            var a = (low - at) / step;
            var b = (high - at) / step;
            enter = MathF.Max(enter, MathF.Min(a, b));
            leave = MathF.Min(leave, MathF.Max(a, b));
        }
        return enter < leave ? enter : float.PositiveInfinity;
    }

    /// <summary>
    /// Where a body walking from <paramref name="from"/> to <paramref name="to"/> heads now: straight there when nothing
    /// is in the way, else for the corner of the first pillar on the line that makes the shortest way round it.
    /// </summary>
    public Vector2 Waypoint(Vector2 from, Vector2 to, float clearance)
    {
        var offset = to - from;
        var distance = offset.Length();
        if (distance < 0.01f) return to;
        var heading = offset / distance;
        var nearest = float.PositiveInfinity;
        GardenPillar? blocking = null;
        foreach (var pillar in Pillars)
        {
            var at = ToPillar(from, heading, pillar, clearance);
            if (at >= nearest || at >= distance) continue;
            nearest = at;
            blocking = pillar;
        }
        if (blocking is not { } block) return to;

        var best = to;
        var shortest = float.PositiveInfinity;
        var rim = clearance + 0.3f;
        for (var corner = 0; corner < 4; corner++)
        {
            var point = new Vector2((corner & 1) == 0 ? block.Min.X - rim : block.Max.X + rim,
                (corner & 2) == 0 ? block.Min.Y - rim : block.Max.Y + rim);
            var leg = Vector2.Distance(from, point);
            // A corner it stands on already is behind it; one across the pillar cannot be walked to
            if (leg < 0.35f || ToPillar(from, (point - from) / leg, block, clearance) < leg) continue;
            var way = leg + Vector2.Distance(point, to);
            if (way >= shortest) continue;
            shortest = way;
            best = point;
        }
        return best;
    }
}
