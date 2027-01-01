using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Railway;
using VoxelEngine.Railway.Carts;

namespace VoxelEngine.WorldGen.RailTunnels;

/// <summary>
/// One dug line between two stations (<see cref="RailLinks.Of"/>), a pure function of its key and the seed: its course
/// cut into spans about <see cref="RailTunnelConfig.SpanBlocks"/> long (<see cref="Spans"/>, each joint shared by the
/// spans either side of it, the first and last at the stations' ports), which of them are missing (a collapsed stretch
/// heaped with rubble, <see cref="Collapsed"/>, or now and then a plain gap), whether the line is dead (unlit and webbed),
/// and the samples of the real track curves, their own table points about a quarter block apart (<see cref="Samples"/>), that the tunnel is dug round. The
/// box (<see cref="MinX"/>..) holds every cell the line can write.
/// </summary>
public sealed class RailLink
{
    private const ulong BreakSalt = 0x7A16UL;

    public RailLink((int X, int Z, int Dir) key, RailNode a, RailNode b, RailPath path)
    {
        Key = key;
        A = a;
        B = b;
        Path = path;
        Hash = SplitMix64.Mix(SplitMix64.Hash(key.X * 2 + key.Dir, key.Z, WorldGenerationConfig.Seed) ^ BreakSalt);
        Dead = SplitMix64.Unit(Hash, 0) < RailTunnelConfig.DeadChance;

        var count = Math.Max(2, (int)MathF.Round(path.Length / RailTunnelConfig.SpanBlocks));
        Collapsed = new bool[count];
        Missing = new bool[count];
        RollBreaks(count);
        var cartSpan = SplitMix64.Unit(Hash, 5) < RailTunnelConfig.LineCartChance ? 1 + (int)(SplitMix64.Unit(Hash, 6) * (count - 2)) : -1;
        var cartKind = SplitMix64.Unit(Hash, 7) < RailTunnelConfig.ChestCartShare ? CartKind.Chest : CartKind.Plain;

        var spans = new GeneratedSpan[count];
        var joints = new float[count + 1];
        var samples = new List<RailSample>(count * 40);
        var distance = 0f;
        for (var k = 0; k < count; k++)
        {
            var (start, startYaw, startGrade) = Joint(k, count);
            var (end, endYaw, endGrade) = Joint(k + 1, count);
            spans[k] = new GeneratedSpan(start, startYaw, startGrade, end, endYaw, endGrade, TrackLook.Old,
                k == cartSpan && !Missing[k] ? cartKind : null);
            // The curve's own table points, the very ones the track watch judges the span's room by
            var curve = new TrackCurve(start, Direction(startYaw, startGrade), end, -Direction(endYaw, endGrade));
            var along = 0f;
            for (var i = 0; i <= curve.Segments; i++)
            {
                if (i > 0) along += Vector3.Distance(curve.Sample(i - 1), curve.Sample(i));
                if (i == 0 && k > 0) continue;
                var heading = curve.Sample(Math.Min(curve.Segments, i + 1)) - curve.Sample(Math.Max(0, i - 1));
                var flat = new Vector2(heading.X, heading.Z);
                flat = flat.LengthSquared() > 1e-8f ? Vector2.Normalize(flat) : Vector2.UnitX;
                samples.Add(new RailSample(curve.Sample(i), new Vector2(-flat.Y, flat.X), distance + along, k));
            }
            distance += curve.Length;
            joints[k + 1] = distance;
        }
        Spans = spans;
        Joints = joints;
        Samples = samples.ToArray();
        Length = distance;

        const float reach = RailTunnelConfig.TunnelHalfWidth + RailTunnelConfig.ShellExtra + 2f;
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (var s in Samples)
        {
            minX = MathF.Min(minX, s.Point.X);
            maxX = MathF.Max(maxX, s.Point.X);
            minZ = MathF.Min(minZ, s.Point.Z);
            maxZ = MathF.Max(maxZ, s.Point.Z);
            minY = MathF.Min(minY, s.Point.Y);
            maxY = MathF.Max(maxY, s.Point.Y);
        }
        MinX = (int)MathF.Floor(minX - reach);
        MaxX = (int)MathF.Ceiling(maxX + reach);
        MinZ = (int)MathF.Floor(minZ - reach);
        MaxZ = (int)MathF.Ceiling(maxZ + reach);
        MinY = (int)MathF.Floor(minY) - 2 - RailTunnelConfig.MaxPropDrop;
        MaxY = (int)MathF.Ceiling(maxY) + RailTunnelConfig.TunnelHeight + 2;
    }

    /// <summary>The link's name: its lesser cell and 0 for +X, 1 for +Z.</summary>
    public (int X, int Z, int Dir) Key { get; }

    /// <summary>The station the line leaves (the lesser cell's).</summary>
    public RailNode A { get; }

    /// <summary>The station it reaches.</summary>
    public RailNode B { get; }

    /// <summary>The course it follows.</summary>
    public RailPath Path { get; }

    /// <summary>What its breaks, dressing and cart roll from.</summary>
    public ulong Hash { get; }

    /// <summary>Whether the line is dead: no lantern lit along it, and cobwebs thick under its frames.</summary>
    public bool Dead { get; }

    /// <summary>Every span of the line in order, missing ones included.</summary>
    public GeneratedSpan[] Spans { get; }

    /// <summary>Whether span k lies under a collapse (its rails gone, its tunnel heaped with rubble).</summary>
    public bool[] Collapsed { get; }

    /// <summary>Whether span k is missing (collapsed, or a plain gap): worldgen leaves it out.</summary>
    public bool[] Missing { get; }

    /// <summary>How far along the line each joint lies (joint k starts span k; the last is the line's end), blocks.</summary>
    public float[] Joints { get; }

    /// <summary>The track's samples, every span's curve table points (<see cref="TrackCurve.Sample"/>), start to end.</summary>
    public RailSample[] Samples { get; }

    /// <summary>The track's length along its spans, blocks.</summary>
    public float Length { get; }

    /// <summary>The box of every cell the line can write.</summary>
    public int MinX { get; }

    public int MinZ { get; }

    public int MaxX { get; }

    public int MaxZ { get; }

    public int MinY { get; }

    public int MaxY { get; }

    // Up to two collapses, never on the spans next to a station, and now and then a single missing span
    private void RollBreaks(int count)
    {
        if (count < 6) return;
        for (var c = 0; c < 2; c++)
        {
            if (SplitMix64.Unit(Hash, 1 + c * 2) >= RailTunnelConfig.CollapseChance) break;
            var k = 2 + (int)(SplitMix64.Unit(Hash, 2 + c * 2) * (count - 4));
            Collapsed[k] = Missing[k] = true;
        }
        for (var k = 2; k < count - 2; k++)
            if (!Missing[k] && SplitMix64.Unit(SplitMix64.Mix(Hash + (ulong)k), 0) < RailTunnelConfig.GapChance)
                Missing[k] = true;
    }

    // Joint j of count: the stations' ports at both ends (level, along their tracks), the course's points between
    private (Vector3 Point, float Yaw, float Grade) Joint(int j, int count)
    {
        if (j == 0) return (Path.Start, YawOf(Path.StartDirection), 0f);
        if (j == count) return (Path.End, YawOf(Path.EndDirection), 0f);
        var along = Path.Length * j / count;
        return (Path.PointAt(along), YawOf(Path.DirectionAt(along)), Path.GradeAt(along));
    }

    private static float YawOf(Vector2 direction) => MathF.Atan2(direction.Y, direction.X);

    private static Vector3 Direction(float yaw, float grade) =>
        Vector3.Normalize(TrackHeading.Horizontal(yaw) + new Vector3(0f, grade, 0f));
}
