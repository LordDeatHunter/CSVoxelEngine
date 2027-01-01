using System;
using System.Numerics;
using VoxelEngine.Interaction;

namespace VoxelEngine.Entities;

/// <summary>
/// One box of a body too long or too wide for a single one (a triceratops' head, a pterodactyl's wing): where a blow, a
/// missile and the crosshair find it, while blocks still stop the one collision box round <see cref="Mob.Position"/>. The
/// boxes stay straight with the world, so each is a little generous on a body that stands askew. GL-free.
/// </summary>
/// <param name="Along">How far ahead of the body's middle its center is, in blocks.</param>
/// <param name="Across">How far to its right.</param>
/// <param name="Up">How high over the feet.</param>
/// <param name="HalfWidth">Half its width and length.</param>
/// <param name="HalfHeight">Half its height.</param>
public readonly record struct BodyPart(float Along, float Across, float Up, float HalfWidth, float HalfHeight);

/// <summary>A body's <see cref="BodyPart"/>s where it stands right now, and what a blow, a ray and a swing ask of them.</summary>
public readonly ref struct BodyParts(ReadOnlySpan<BodyPart> parts, Vector3 feet, float facing, float scale)
{
    private readonly ReadOnlySpan<BodyPart> _parts = parts;

    private Vector3 CenterOf(in BodyPart part)
    {
        var (sin, cos) = MathF.SinCos(facing);
        return feet + scale * new Vector3(part.Across * cos - part.Along * sin, part.Up, -part.Across * sin - part.Along * cos);
    }

    private Vector3 HalfOf(in BodyPart part) => scale * new Vector3(part.HalfWidth, part.HalfHeight, part.HalfWidth);

    /// <summary>Whether a box of half edge <paramref name="halfExtent"/> about <paramref name="center"/> touches a part.</summary>
    public bool Overlap(Vector3 center, float halfExtent)
    {
        foreach (ref readonly var part in _parts)
        {
            var apart = Vector3.Abs(center - CenterOf(part));
            var reach = HalfOf(part) + new Vector3(halfExtent + 0.05f);
            if (apart.X <= reach.X && apart.Y <= reach.Y && apart.Z <= reach.Z) return true;
        }
        return false;
    }

    /// <summary>The nearest part, grown by <paramref name="margin"/>, that a ray enters within <paramref name="range"/>, at
    /// distance <paramref name="t"/>.</summary>
    public bool RayMeets(Vector3 origin, Vector3 direction, float range, float margin, out float t)
    {
        t = range;
        var met = false;
        foreach (ref readonly var part in _parts)
        {
            var center = CenterOf(part);
            var half = HalfOf(part) + new Vector3(margin);
            if (!BlockRaycaster.RayIntersectsBox(origin, direction, center - half, center + half, t, out var at, out _)) continue;
            t = at;
            met = true;
        }
        return met;
    }

    /// <summary>The center of the part nearest <paramref name="point"/>.</summary>
    public Vector3 Nearest(Vector3 point)
    {
        var nearest = CenterOf(_parts[0]);
        foreach (ref readonly var part in _parts[1..])
        {
            var center = CenterOf(part);
            if (Vector3.DistanceSquared(point, center) < Vector3.DistanceSquared(point, nearest)) nearest = center;
        }
        return nearest;
    }

    /// <summary>Every part's center into <paramref name="into"/>, the one nearest the line of a swing from
    /// <paramref name="from"/> along <paramref name="direction"/> first; returns how many.</summary>
    public int AimPoints(Vector3 from, Vector3 direction, Span<Vector3> into)
    {
        var best = 0;
        var bestOff = float.PositiveInfinity;
        for (var i = 0; i < _parts.Length; i++)
        {
            into[i] = CenterOf(_parts[i]);
            var to = into[i] - from;
            var off = (to - direction * MathF.Max(0f, Vector3.Dot(to, direction))).LengthSquared();
            if (off >= bestOff) continue;
            bestOff = off;
            best = i;
        }
        (into[0], into[best]) = (into[best], into[0]);
        return _parts.Length;
    }
}
