using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// The plan and the walls of one dry tower, round its own center: a convex polygon of four faces, slightly turned, with one
/// to four corners cut off. Each face climbs almost sheer from a splayed foot, steps back at a ledge on some, and is split
/// along its length into buttresses, columns and flutes (<see cref="RockStrips"/>) with deep cracks between them; some
/// buttresses end in a bench below the crown. The splits run the whole height, so the wall reads as upright columns.
/// An immutable pure value.
/// </summary>
internal sealed class DryTowerPlan
{
    private readonly record struct Face(Vector2 Normal, float Distance, float Batter, float FootWidth, float FootShare,
        float LedgeAt, float Ledge, ulong Hash);

    private readonly Face[] _faces;
    private readonly Vector2[] _corners;

    internal DryTowerPlan(float yaw, float halfLength, float halfWidth, ulong hash)
    {
        float Roll(int index, float min, float max) => MathUtils.Lerp(min, max, SplitMix64.Unit(hash, index));
        var faces = new List<Face>();
        Add(0f, halfLength);
        Add(MathF.PI, halfLength);
        Add(MathF.PI * 0.5f, halfWidth);
        Add(MathF.PI * 1.5f, halfWidth);
        var corners = 1 + (int)(SplitMix64.Unit(hash, 1) * DryTowerConfig.MaxCorners);
        var first = (int)(SplitMix64.Unit(hash, 2) * 4f);
        for (var k = 0; k < corners; k++)
        {
            var along = (first + k) % 4 is 0 or 3 ? 1f : -1f;
            var across = (first + k) % 4 < 2 ? 1f : -1f;
            var angle = MathF.Atan2(halfWidth, halfLength) + Roll(10 + k, -0.3f, 0.3f);
            var (sin, cos) = MathF.SinCos(angle);
            Add(MathF.Atan2(across * sin, along * cos),
                (halfLength * cos + halfWidth * sin) * Roll(20 + k, DryTowerConfig.MinCornerCut, DryTowerConfig.MaxCornerCut));
        }
        _faces = [.. faces];
        _corners = Clip(_faces, (halfLength + halfWidth) * 2f);

        void Add(float angle, float distance)
        {
            var b = 30 + faces.Count * 8;
            var (sin, cos) = MathF.SinCos(yaw + angle + Roll(b, -DryTowerConfig.FaceTurn, DryTowerConfig.FaceTurn));
            var ledge = SplitMix64.Unit(hash, b + 1) < DryTowerConfig.LedgeChance ? Roll(b + 2, 1.2f, DryTowerConfig.MaxLedge) : 0f;
            faces.Add(new Face(new Vector2(cos, sin), distance, Roll(b + 3, DryTowerConfig.MinBatter, DryTowerConfig.MaxBatter),
                Roll(b + 4, DryTowerConfig.MinFootWidth, DryTowerConfig.MaxFootWidth),
                Roll(b + 5, DryTowerConfig.MinFootShare, DryTowerConfig.MaxFootShare), Roll(b + 6, 0.35f, 0.8f), ledge,
                SplitMix64.Mix(hash + (ulong)b)));
        }
    }

    /// <summary>The polygon's corners, in order.</summary>
    internal ReadOnlySpan<Vector2> Corners => _corners;

    /// <summary>How far the plan reaches along <paramref name="direction"/>.</summary>
    internal float Support(Vector2 direction)
    {
        var most = float.MinValue;
        foreach (var corner in _corners) most = MathF.Max(most, Vector2.Dot(corner, direction));
        return most;
    }

    /// <summary>The distance of <paramref name="p"/> from the plan's outline, 0 inside.</summary>
    internal float Distance(Vector2 p)
    {
        var inside = true;
        foreach (var face in _faces)
            if (Vector2.Dot(face.Normal, p) > face.Distance) inside = false;
        if (inside) return 0f;
        var least = float.MaxValue;
        for (var i = 0; i < _corners.Length; i++)
        {
            var a = _corners[i];
            var side = _corners[(i + 1) % _corners.Length] - a;
            var t = Math.Clamp(Vector2.Dot(p - a, side) / MathF.Max(side.LengthSquared(), 1e-6f), 0f, 1f);
            least = MathF.Min(least, Vector2.DistanceSquared(p, a + side * t));
        }
        return MathF.Sqrt(least);
    }

    /// <summary>The least distance between this plan and <paramref name="other"/> standing <paramref name="offset"/> from it,
    /// as long as they do not overlap: between convex outlines it always starts at a corner of one.</summary>
    internal float GapTo(DryTowerPlan other, Vector2 offset)
    {
        var least = float.MaxValue;
        foreach (var corner in other._corners) least = MathF.Min(least, Distance(corner + offset));
        foreach (var corner in _corners) least = MathF.Min(least, other.Distance(corner - offset));
        return least;
    }

    /// <summary>How high the walls let the rock stand at <paramref name="p"/> in a tower <paramref name="height"/> tall: 0
    /// off it. <paramref name="cracked"/> is whether the column stands in a crack.</summary>
    internal float WallRise(Vector2 p, float height, out bool cracked)
    {
        cracked = false;
        var rise = float.MaxValue;
        foreach (var face in _faces)
        {
            var depth = face.Distance - Vector2.Dot(face.Normal, p);
            if (depth <= 0f) return 0f;
            var here = FaceRise(face, depth, face.Normal.X * p.Y - face.Normal.Y * p.X, height, out var crack);
            if (here >= rise) continue;
            rise = here;
            cracked = crack;
        }
        return rise;
    }

    // The rise one face allows depth blocks behind its plane, s blocks along it
    private static float FaceRise(in Face face, float depth, float s, float height, out bool crack)
    {
        crack = false;
        // Deeper than every split, foot, ledge and lean together: the crown's own
        if (depth > DryTowerConfig.ButtressDepth + DryTowerConfig.ColumnDepth + 1f + DryTowerConfig.MaxCrackDepth
            + face.FootWidth + face.Ledge + face.Batter * height) return height;

        var buttress = RockStrips.At(s, DryTowerConfig.ButtressWidth, face.Hash, out var edge);
        var column = RockStrips.At(s, DryTowerConfig.ColumnWidth, face.Hash + 1, out _);
        var flute = RockStrips.At(s, DryTowerConfig.FluteWidth, face.Hash + 2, out _);
        var stand = SplitMix64.Unit(buttress, 0);
        depth -= stand * stand * DryTowerConfig.ButtressDepth + SplitMix64.Unit(column, 0) * DryTowerConfig.ColumnDepth
                 + (SplitMix64.Unit(flute, 0) < DryTowerConfig.FluteShare ? 1f : 0f);
        var bench = SplitMix64.Unit(buttress, 1) < DryTowerConfig.BenchChance
                    && depth < MathUtils.Lerp(DryTowerConfig.MinBench, DryTowerConfig.MaxBench, SplitMix64.Unit(buttress, 2))
            ? height * MathUtils.Lerp(0.25f, 0.9f, SplitMix64.Unit(buttress, 3)) - 4f * SplitMix64.Unit(column, 1)
            : float.MaxValue;
        if (edge < MathUtils.Lerp(DryTowerConfig.MinCrackHalf, DryTowerConfig.MaxCrackHalf, SplitMix64.Unit(buttress, 4))
            && SplitMix64.Unit(buttress, 5) < DryTowerConfig.CrackChance)
        {
            crack = true;
            depth -= MathUtils.Lerp(DryTowerConfig.MinCrackDepth, DryTowerConfig.MaxCrackDepth, SplitMix64.Unit(buttress, 6));
        }
        if (depth <= 0f) return 0f;

        var foot = face.FootShare * height;
        if (depth < face.FootWidth) return MathF.Min(bench, foot * depth / face.FootWidth);
        depth -= face.FootWidth;
        var rise = foot + depth / face.Batter;
        var ledgeAt = face.LedgeAt * height;
        if (rise > ledgeAt) rise = MathF.Max(ledgeAt, rise - face.Ledge / face.Batter);
        return MathF.Min(bench, rise);
    }

    // The polygon every face's half plane leaves of a large square
    private static Vector2[] Clip(Face[] faces, float half)
    {
        List<Vector2> kept = [new(-half, -half), new(half, -half), new(half, half), new(-half, half)];
        foreach (var face in faces)
        {
            var next = new List<Vector2>();
            for (var i = 0; i < kept.Count; i++)
            {
                var a = kept[i];
                var b = kept[(i + 1) % kept.Count];
                var da = Vector2.Dot(face.Normal, a) - face.Distance;
                var db = Vector2.Dot(face.Normal, b) - face.Distance;
                if (da <= 0f) next.Add(a);
                if (da < 0f != db < 0f) next.Add(a + (b - a) * (da / (da - db)));
            }
            kept = next;
        }
        return [.. kept];
    }
}
