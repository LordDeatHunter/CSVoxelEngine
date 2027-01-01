using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Ranges;

/// <summary>
/// Lays one trail up a trailed range's flank along a <see cref="TrailWalk"/>: moved into the face where the trail is to be
/// carved and out of it where it is to extrude, its switchbacks rounded, its height held to a grade that never climbs a block
/// in a block, and refused when it kinks or two of its legs come too close. A pure function of the face and the hash.
/// </summary>
internal static class TrailTracer
{
    private const float Step = TrailWalk.Step;

    /// <summary>A trail up <paramref name="face"/> reaching height <paramref name="goal"/>, or null when this hash's walk
    /// does not get there. An <paramref name="open"/> one is never carved under rock nor built out of the slope.</summary>
    internal static RangeTrail? Trace(ITrailFace face, ulong hash, float goal, bool open = false)
    {
        var walk = new TrailWalk(face, hash, goal);
        return walk.Run() ? Lay(hash, walk.Strides, walk.Turns, open) : null;
    }

    private static RangeTrail? Lay(ulong hash, List<TrailStride> walk, List<int> turns, bool open)
    {
        var points = new List<TrailNode>(walk.Count + 8 * turns.Count);
        var nextTurn = 0;
        var kinds = new TrailStretches(SplitMix64.Mix(hash + 77), Slopes(walk));
        for (var i = 0; i < walk.Count; i++)
        {
            var stride = walk[i];
            // How far the last switchback under and the next over this point still hold it off the face
            var (inset, free) = (0f, 1f);
            if (nextTurn > 0) Hold(walk, turns[nextTurn - 1], i - turns[nextTurn - 1] - 1, 1f, ref inset, ref free);
            if (nextTurn < turns.Count) Hold(walk, turns[nextTurn], turns[nextTurn] - i, -1f, ref inset, ref free);
            free *= open ? 0f : MathUtils.SmoothStep(8f, 24f, MathF.Min(i, walk.Count - 1 - i) * Step);
            var (carve, extrude) = kinds.At(i * Step);
            carve *= free;
            extrude *= free;
            inset += TrailRangeConfig.CarveInset * carve - TrailRangeConfig.ExtrudeOutset * extrude;
            var half = MathUtils.Lerp(TrailRangeConfig.MinHalfWidth, TrailRangeConfig.MaxHalfWidth,
                0.5f + 0.5f * MathF.Sin(i * 0.11f + 6f * SplitMix64.Unit(hash, 5)) * MathF.Cos(i * 0.043f));
            points.Add(new TrailNode(stride.X + stride.UpX * inset, stride.Z + stride.UpZ * inset, stride.Y, half, stride.UpX,
                stride.UpZ, carve, extrude, free > 0.9f && kinds.HasRim(i * Step)));
            if (nextTurn >= turns.Count || turns[nextTurn] != i) continue;
            Round(walk[i], walk[i + 1], points);
            nextTurn++;
        }
        for (var pass = 0; pass < 3; pass++) Smooth(points);
        return Settle(points);
    }

    // The mean steepness of the face round each stride
    private static float[] Slopes(List<TrailStride> walk)
    {
        var slopes = new float[walk.Count];
        for (var i = 0; i < slopes.Length; i++)
        {
            for (var j = -3; j <= 3; j++) slopes[i] += walk[Math.Clamp(i + j, 0, walk.Count - 1)].Slope;
            slopes[i] /= 7f;
        }
        return slopes;
    }

    private static void Hold(List<TrailStride> walk, int turn, int strides, float way, ref float inset, ref float free)
    {
        var slope = MathF.Max(walk[turn].Slope, 0.35f);
        var ease = TrailWalk.EaseOf(slope);
        var held = 1f - MathUtils.SmoothStep(0f, ease, strides * Step);
        // The upper leg already starts higher up the face by what the round climbs
        inset += held * (way * TrailRangeConfig.TurnRadius - (way > 0f ? MathF.Min(TrailWalk.TurnClimb / slope, TrailRangeConfig.TurnRadius) : 0f));
        free *= MathUtils.SmoothStep(0.4f * ease, 0.7f * ease, strides * Step);
    }

    // The half circle from the end of one leg to the start of the next
    private static void Round(in TrailStride end, in TrailStride next, List<TrailNode> points)
    {
        const int parts = 8;
        var last = points[^1];
        var (backX, backZ) = points.Count > 1 ? (last.X - points[^2].X, last.Z - points[^2].Z) : (0f, 0f);
        // Along the leg's own way, square to the slope
        var side = backX * -end.UpZ + backZ * end.UpX < 0f ? -1f : 1f;
        const float r = TrailRangeConfig.TurnRadius;
        for (var k = 1; k < parts; k++)
        {
            var angle = MathF.PI * k / parts;
            var up = -r * MathF.Cos(angle);
            var out_ = r * MathF.Sin(angle) * side;
            points.Add(new TrailNode(end.X + end.UpX * up - end.UpZ * out_, end.Z + end.UpZ * up + end.UpX * out_,
                MathUtils.Lerp(end.Y, next.Y, k / (float)parts), TrailRangeConfig.MaxHalfWidth, end.UpX, end.UpZ, 0f, 0f, false));
        }
    }

    private static void Smooth(List<TrailNode> points)
    {
        var before = points[0];
        for (var i = 1; i < points.Count - 1; i++)
        {
            var (here, after) = (points[i], points[i + 1]);
            points[i] = here with
            {
                X = 0.25f * (before.X + after.X) + 0.5f * here.X,
                Z = 0.25f * (before.Z + after.Z) + 0.5f * here.Z,
                Y = 0.25f * (before.Y + after.Y) + 0.5f * here.Y,
            };
            before = here;
        }
    }

    // Holds the height to a walkable grade that never falls, shuts the roofs where another leg runs near, and refuses a
    // trail that kinks or crowds itself
    private static RangeTrail? Settle(List<TrailNode> points)
    {
        var nodes = points.ToArray();
        var arc = new float[nodes.Length];
        for (var i = 1; i < nodes.Length; i++)
        {
            var (dx, dz) = (nodes[i].X - nodes[i - 1].X, nodes[i].Z - nodes[i - 1].Z);
            var length = MathF.Sqrt(dx * dx + dz * dz);
            if (length < 0.3f) return null;
            arc[i] = arc[i - 1] + length;
            nodes[i] = nodes[i] with
            {
                Y = Math.Clamp(nodes[i].Y, nodes[i - 1].Y, nodes[i - 1].Y + TrailRangeConfig.SteepestGrade * length),
            };
            if (i < 2) continue;
            var (bx, bz) = (nodes[i - 1].X - nodes[i - 2].X, nodes[i - 1].Z - nodes[i - 2].Z);
            var turned = MathF.Abs(MathF.Atan2(bx * dz - bz * dx, bx * dx + bz * dz));
            if (turned > 0.32f * MathF.Max(length, 1f)) return null;
        }
        const float roofGap = TrailRangeConfig.RoofLegGap;
        for (var i = 0; i < nodes.Length; i++)
        for (var j = i + 1; j < nodes.Length; j++)
        {
            // Skip the nodes no straight line could bring back near enough, two blocks apart each
            var (dx, dz) = (nodes[i].X - nodes[j].X, nodes[i].Z - nodes[j].Z);
            var d = MathF.Sqrt(dx * dx + dz * dz);
            if (d >= roofGap)
            {
                j += (int)((d - roofGap) / 3f);
                continue;
            }
            if (arc[j] - arc[i] < 2.2f * MathF.Max(d, TrailRangeConfig.LegGap)) continue;
            if (d < TrailRangeConfig.LegGap) return null;
            nodes[i] = nodes[i] with { Carve = 0f };
            nodes[j] = nodes[j] with { Carve = 0f };
        }
        return new RangeTrail(nodes);
    }
}
