using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.DesertHollows;

/// <summary>
/// The ground plan of one desert hollow, rolled from its hash: the lobed rim, the cleft that comes down a ramp from the
/// basin's floor and winds across the middle, the clefts that branch off it and pinch out, the rooms where the trees stand,
/// the shallow gullies that lead to it, the way out over the rim, and the fins, towers and fallen slabs that keep clear of
/// all of those.
/// </summary>
internal sealed class HollowPlan
{
    private const float StepBlocks = 5f;
    // The room between the middle of the ramp and that of any other stretch of cleft
    private const int WayTries = 24;
    private const float RampClear = DesertHollowConfig.RampHalf + DesertHollowConfig.MaxRoomHalf + 1f;

    // A pillar whose top lies this far down has lost its cap
    private const int CapReach = DesertHollowConfig.CapRows + DesertHollowConfig.NeckRows;

    private readonly SplitMix64 _random;
    private readonly HollowRim _rim;
    private readonly float _depth;
    private readonly float _cleftDepth;
    private readonly List<HollowPath> _clefts = [];
    private readonly List<HollowPath> _gullies = [];
    private readonly List<HollowSpot> _pillars = [];
    private readonly List<HollowSpot> _slabs = [];
    private readonly List<HollowSpot> _rooms = [];

    /// <summary>Positions are offsets from the hollow's middle.</summary>
    internal HollowPlan(ulong hash, in HollowRim rim, float radius, float depth, float deepest)
    {
        _random = new SplitMix64(hash);
        _rim = rim;
        _depth = depth;
        _cleftDepth = MathF.Min(deepest - depth,
            _random.NextFloat(DesertHollowConfig.MinCleftDepth, DesertHollowConfig.MaxCleftDepth));

        // The main cleft runs the long way
        var heading = rim.Heading + (_random.NextFloat() < 0.5f ? 0f : MathF.PI) + _random.NextFloat(-0.4f, 0.4f);
        AddMainCleft(heading);
        // A small basin has no room for many
        var wide = MathUtils.InverseLerp(DesertHollowConfig.MinRadius, DesertHollowConfig.MaxRadius, radius);
        var most = (int)MathF.Round(MathUtils.Lerp(DesertHollowConfig.MinBranches + 1, DesertHollowConfig.MaxBranches, wide));
        var branches = DesertHollowConfig.MinBranches + _random.NextInt(most - DesertHollowConfig.MinBranches + 1);
        for (var i = 0; i < branches; i++) AddBranch(i, branches);
        // The way out lies off to the side of the ramp's foot, so the walk between them crosses the basin
        var tries = 0;
        do
        {
            WayAngle = heading + (_random.NextFloat() < 0.5f ? -1f : 1f) * _random.NextFloat(0.5f, 1.3f + 0.05f * tries);
            Way = MakeWay(WayAngle);
        } while (++tries < WayTries && !LeadsToRamp(Way));
        AddGullies(heading);
        AddFins(WayAngle);
        AddTowers();
        AddSlabs();
    }

    /// <summary>The way out: from the plain outside the rim down a notch and a fan of rubble to the basin's floor.</summary>
    internal HollowPath Way { get; }

    /// <summary>The direction the way out leaves in.</summary>
    internal float WayAngle { get; }

    internal HollowPath[] Clefts => _clefts.ToArray();
    internal HollowPath[] Gullies => _gullies.ToArray();
    internal HollowSpot[] Pillars => _pillars.ToArray();
    internal HollowSpot[] Slabs => _slabs.ToArray();
    internal HollowSpot[] Rooms => _rooms.ToArray();

    private void AddMainCleft(float heading)
    {
        var (startX, startZ) = Polar(heading, 0.6f * RimAt(heading));
        var far = heading + MathF.PI + _random.NextFloat(-0.6f, 0.6f);
        var (endX, endZ) = Polar(far, 0.52f * RimAt(far));
        List<(float X, float Z)> line;
        float length, ramp;
        var swing = _random.NextFloat(9f, 15f);
        do
        {
            line = Wind(startX, startZ, endX, endZ, swing, 1.3f);
            length = LengthOf(line);
            ramp = MathF.Min(DesertHollowConfig.RampRun * _cleftDepth, 0.62f * length);
            // A line that bends back on its own ramp would cut it off: straighter, then
            swing *= 0.8f;
        } while (swing > 1f && MeetsOwnRamp(line, ramp));
        var rooms = new List<float> { ramp + _random.NextFloat(8f, 11f) };
        // The last keeps off the end, which pinches shut
        while (rooms[^1] + 19f < length - 12f)
            rooms.Add(MathF.Min(rooms[^1] + _random.NextFloat(19f, 29f), length - 12f));
        AddCleft(line, length, ramp, rooms);
    }

    private static bool MeetsOwnRamp(List<(float X, float Z)> line, float ramp)
    {
        const float clear = 2f * RampClear;
        var alongRamp = 0f;
        for (var i = 1; i < line.Count && alongRamp < ramp; i++)
        {
            alongRamp += Apart(line[i - 1], line[i]);
            var between = 0f;
            for (var k = i + 1; k < line.Count; k++)
            {
                between += Apart(line[k - 1], line[k]);
                if (between > clear && Apart(line[i], line[k]) < RampClear) return true;
            }
        }
        return false;
    }

    // A cleft off a floor-level spot of an earlier one, winding out sideways until it pinches shut
    private void AddBranch(int index, int count)
    {
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var parent = index >= 2 && _random.NextFloat() < 0.5f ? _clefts[1 + _random.NextInt(_clefts.Count - 1)] : _clefts[0];
            var points = parent.Points;
            var floorFrom = 0;
            while (floorFrom < points.Length - 1 && points[floorFrom].Depth < _depth + _cleftDepth - 0.5f) floorFrom++;
            var span = points.Length - 2 - floorFrom;
            if (span < 1) continue;
            var at = floorFrom + (int)(span * (index + _random.NextFloat()) / count);
            var (from, next) = (points[at], points[at + 1]);
            var along = MathF.Atan2(next.Z - from.Z, next.X - from.X);
            var side = ((index + attempt) & 1) == 0 ? 1f : -1f;
            var turn = along + side * _random.NextFloat(0.75f, 1.6f);
            var length = _random.NextFloat(22f, 50f);
            var (endX, endZ) = (from.X + length * MathF.Cos(turn), from.Z + length * MathF.Sin(turn));
            if (_rim.Inside(endX, endZ) < DesertHollowConfig.CleftRimGap) continue;
            var line = Wind(from.X, from.Z, endX, endZ, _random.NextFloat(2f, 5f), 0.9f);
            if (CrossesRamp(line)) continue;
            var whole = LengthOf(line);
            AddCleft(line, whole, 0f, whole > 27f ? [_random.NextFloat(0.42f, 0.62f) * whole] : []);
            return;
        }
    }

    // Whether a cleft along the line would cut a trench through the main one's ramp, the only walk up from the floor
    private bool CrossesRamp(List<(float X, float Z)> line)
    {
        foreach (var (x, z) in line)
            if (_clefts[0].TryNearest(x, z, RampClear, out var at) && at.Depth < _depth + _cleftDepth - 0.5f) return true;
        return false;
    }

    private void AddCleft(List<(float X, float Z)> line, float length, float ramp, List<float> rooms)
    {
        var points = new List<HollowPathVertex>();
        var phase = _random.NextFloat(0f, MathF.Tau);
        var roomHalf = rooms.ConvertAll(_ => _random.NextFloat(DesertHollowConfig.MinRoomHalf, DesertHollowConfig.MaxRoomHalf));
        var along = 0f;
        for (var i = 0; i < line.Count; i++)
        {
            var (x, z) = line[i];
            if (i > 0) along += Apart(line[i - 1], line[i]);
            var swell = 0.5f + 0.5f * MathF.Sin(phase + along * 0.21f) * MathF.Cos(phase * 1.7f + along * 0.083f);
            var half = MathUtils.Lerp(DesertHollowConfig.MinCleftHalf, DesertHollowConfig.MaxCleftHalf, swell);
            var top = DesertHollowConfig.SlitTopHalf;
            var climbed = ramp > 0f ? MathUtils.Clamp01(along / ramp) : 1f;
            if (climbed < 1f) (half, top) = (MathF.Max(half, DesertHollowConfig.RampHalf), DesertHollowConfig.RampHalf);
            for (var r = 0; r < rooms.Count; r++)
            {
                var off = (along - rooms[r]) / DesertHollowConfig.RoomLength;
                var bump = MathF.Exp(-off * off);
                half = MathF.Max(half, roomHalf[r] * bump);
                top = MathF.Max(top, DesertHollowConfig.RoomTopHalf * bump);
            }
            // The far end pinches shut
            var pinch = MathUtils.SmoothStep(0f, 9f, length - along);
            points.Add(new HollowPathVertex(x, z, half * pinch, _depth + _cleftDepth * climbed, top * pinch));
        }
        var path = new HollowPath(points);
        _clefts.Add(path);
        for (var r = 0; r < rooms.Count; r++)
            if (PointAlong(line, rooms[r]) is var (x, z)) _rooms.Add(new HollowSpot(x, z, roomHalf[r], 0f));
    }

    private HollowPath MakeWay(float angle)
    {
        var rim = RimAt(angle);
        var run = DesertHollowConfig.WayRun * _depth;
        const float outside = 9f;
        var bend = _random.NextFloat(-0.35f, 0.35f);
        var points = new List<HollowPathVertex>();
        for (var along = 0f; along <= run; along += StepBlocks)
        {
            var share = along / run;
            // It swings to one side on the way down
            var (x, z) = Polar(angle + bend * share * share, rim + outside - along);
            points.Add(new HollowPathVertex(x, z, DesertHollowConfig.WayHalf, along / DesertHollowConfig.WayRun, 0f));
        }
        var last = Polar(angle + bend, rim + outside - run);
        points.Add(new HollowPathVertex(last.X, last.Z, DesertHollowConfig.WayHalf, _depth, 0f));
        return new HollowPath(points);
    }

    // Whether one can walk from the way's foot to the ramp's head with no cleft between
    private bool LeadsToRamp(HollowPath way)
    {
        var (foot, head) = (way.Points[^1], _clefts[0].Points[0]);
        var distance = Apart((foot.X, foot.Z), (head.X, head.Z));
        // The last blocks before the head are the ramp's own
        for (var left = distance; left > 2f * DesertHollowConfig.RampHalf; left -= 2f)
        {
            var share = left / distance;
            var (x, z) = (MathUtils.Lerp(head.X, foot.X, share), MathUtils.Lerp(head.Z, foot.Z, share));
            foreach (var cleft in _clefts)
                if (cleft.TryNearest(x, z, DesertHollowConfig.RampHalf + 1f, out _)) return false;
        }
        return true;
    }

    private void AddGullies(float heading)
    {
        var ramp = _clefts[0].Points[0];
        var count = 2 + _random.NextInt(3);
        for (var i = 0; i < count; i++)
        {
            var angle = heading + (i - 0.5f * (count - 1)) * 0.75f + _random.NextFloat(-0.2f, 0.2f);
            var (x, z) = Polar(angle, 0.88f * RimAt(angle));
            AddGully(Wind(x, z, ramp.X, ramp.Z, _random.NextFloat(2f, 5f), 1.6f));
        }
        // And one from the foot of the way out to the ramp, so the walk is plain to see
        var foot = Way.Points[^1];
        AddGully(Wind(foot.X, foot.Z, ramp.X, ramp.Z, _random.NextFloat(2f, 5f), 1.2f));
    }

    private void AddGully(List<(float X, float Z)> line) =>
        _gullies.Add(new HollowPath(line.ConvertAll(p => new HollowPathVertex(p.X, p.Z, 1f, 0f, 0f))));

    // Rows of pillars from the rim inward: a wall at first, columns further on, a lone tower at the tip
    private void AddFins(float wayAngle)
    {
        var count = DesertHollowConfig.MinFins + _random.NextInt(DesertHollowConfig.MaxFins - DesertHollowConfig.MinFins + 1);
        for (var i = 0; i < count; i++)
        {
            var angle = wayAngle + MathF.Tau * (i + 0.5f + _random.NextFloat(-0.3f, 0.3f)) / count;
            var rim = RimAt(angle);
            var (x, z) = Polar(angle, rim + 3f);
            var direction = angle + MathF.PI + _random.NextFloat(-0.55f, 0.55f);
            var bend = _random.NextFloat(-0.05f, 0.05f);
            var length = rim * _random.NextFloat(0.3f, 0.62f);
            var bulk = _random.NextFloat(0.85f, 1.35f);
            var spaced = _random.NextFloat(0.95f, 1.25f);
            for (var along = 0f; along < length;)
            {
                var share = along / length;
                var radius = bulk * _random.NextFloat(DesertHollowConfig.MinPillar, DesertHollowConfig.MaxPillar)
                             * MathUtils.Lerp(1.1f, 0.8f, share);
                var drop = share < 0.45f ? _random.NextInt(2)
                    : _random.NextFloat() < 0.7f ? _random.NextInt(4) : _random.NextInt(7, 17);
                TryPillar(x, z, radius, drop);
                var step = radius * spaced * MathUtils.Lerp(1f, 2.5f, share);
                along += step;
                direction += bend;
                x += step * MathF.Cos(direction);
                z += step * MathF.Sin(direction);
            }
        }
    }

    private void AddTowers()
    {
        var count = DesertHollowConfig.MinTowers + _random.NextInt(DesertHollowConfig.MaxTowers - DesertHollowConfig.MinTowers + 1);
        for (var i = 0; i < count; i++)
        {
            var angle = _random.NextFloat(0f, MathF.Tau);
            var (x, z) = Polar(angle, RimAt(angle) * _random.NextFloat(0.42f, 0.86f));
            var radius = _random.NextFloat(DesertHollowConfig.MinPillar, DesertHollowConfig.MaxPillar);
            var drop = _random.NextFloat() < 0.65f ? _random.NextInt(4) : _random.NextInt(6, 18);
            if (!TryPillar(x, z, radius, drop) || _random.NextFloat() < 0.45f) continue;
            // Some stand by twos, the second a little lower
            var beside = _random.NextFloat(0f, MathF.Tau);
            TryPillar(x + 1.9f * radius * MathF.Cos(beside), z + 1.9f * radius * MathF.Sin(beside), 0.8f * radius,
                drop + _random.NextInt(1, 6));
        }
    }

    private bool TryPillar(float x, float z, float radius, int drop)
    {
        if (!IsOpenGround(x, z, radius + 5f)) return false;
        if (drop < CapReach && _random.NextFloat() < DesertHollowConfig.BarePillarShare) drop = CapReach + _random.NextInt(3);
        _pillars.Add(new HollowSpot(x, z, radius, drop));
        return true;
    }

    private void AddSlabs()
    {
        for (var i = 0; i < DesertHollowConfig.MaxSlabs; i++)
        {
            var angle = _random.NextFloat(0f, MathF.Tau);
            var radius = _random.NextFloat(0.9f, 2.5f);
            var (x, z) = Polar(angle, RimAt(angle) * _random.NextFloat(0.5f, 0.97f));
            if (IsOpenGround(x, z, radius + 1.5f)) _slabs.Add(new HollowSpot(x, z, radius, radius > 1.7f ? 2f : 1f));
        }
    }

    // Whether a rock at (x, z) leaves the clefts, their rims and the way out clear by reach
    private bool IsOpenGround(float x, float z, float reach)
    {
        if (Way.TryNearest(x, z, reach + DesertHollowConfig.WayHalf, out _)) return false;
        foreach (var cleft in _clefts)
            if (cleft.TryNearest(x, z, reach + DesertHollowConfig.CleftClearance, out _)) return false;
        return true;
    }

    private float RimAt(float angle) => _rim.At(angle);

    private static (float X, float Z) Polar(float angle, float distance) =>
        (distance * MathF.Cos(angle), distance * MathF.Sin(angle));

    // A line from one point to the other that swings to both sides of the straight way
    private List<(float X, float Z)> Wind(float fromX, float fromZ, float toX, float toZ, float swing, float turns)
    {
        var (dx, dz) = (toX - fromX, toZ - fromZ);
        var length = MathF.Sqrt(dx * dx + dz * dz);
        var steps = Math.Max(2, (int)(length / StepBlocks));
        var (wide, tight) = (_random.NextFloat(0f, MathF.Tau), _random.NextFloat(0f, MathF.Tau));
        var line = new List<(float X, float Z)>(steps + 1);
        for (var i = 0; i <= steps; i++)
        {
            var share = i / (float)steps;
            var ends = MathUtils.SmoothStep(0f, 0.2f, share) * MathUtils.SmoothStep(0f, 0.2f, 1f - share);
            var off = ends * (swing * MathF.Sin(wide + MathF.Tau * turns * share)
                              + 0.3f * swing * MathF.Sin(tight + MathF.Tau * 2.7f * turns * share));
            line.Add((fromX + dx * share - dz / length * off, fromZ + dz * share + dx / length * off));
        }
        return line;
    }

    private static float Apart((float X, float Z) a, (float X, float Z) b) =>
        MathF.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z));

    private static float LengthOf(List<(float X, float Z)> line)
    {
        var length = 0f;
        for (var i = 1; i < line.Count; i++) length += Apart(line[i - 1], line[i]);
        return length;
    }

    private static (float X, float Z) PointAlong(List<(float X, float Z)> line, float along)
    {
        for (var i = 1; i < line.Count; i++)
        {
            var step = Apart(line[i - 1], line[i]);
            if (along <= step)
                return (MathUtils.Lerp(line[i - 1].X, line[i].X, along / step), MathUtils.Lerp(line[i - 1].Z, line[i].Z, along / step));
            along -= step;
        }
        return line[^1];
    }
}
