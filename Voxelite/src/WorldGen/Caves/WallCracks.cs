using System;
using System.Numerics;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// How a cavern's cracks are drawn (<see cref="WallCracks.Build"/>): how many leave it, how long and wide they are, how
/// much they wander and climb, the lowest y a crack may sink to, the yaw the first leaves at, the turn between one and the
/// next (0 spreads them evenly round), how far a crack's heading may drift from the one it left at (unbounded by
/// default), and how far out toward the wall it starts, as a share of the radii.
/// </summary>
internal readonly record struct CrackShape(
    int MinCount,
    int MaxCount,
    int MinLength,
    int MaxLength,
    float MinRadius,
    float MaxRadius,
    float YawJitter,
    float YawWander,
    float MaxPitch,
    float MinY,
    float FirstYaw = 0f,
    float Spacing = 0f,
    float MaxDrift = float.PositiveInfinity,
    float StartShare = 0.8f);

/// <summary>
/// Worm cracks leaving a carved cavern (a spider den, an outpost's hall) into the caves round it, GL-free and a pure
/// function of the seed it is given: each leaves low on the wall, spread round it, and wanders out a block a node with a
/// heading that drifts a little each block, a slope held to the walkable and a bore that narrows as it goes.
/// </summary>
internal static class WallCracks
{
    /// <summary>The cracks of a cavern whose floor center is <paramref name="floorCenter"/> and whose radii are
    /// <paramref name="radiusX"/> and <paramref name="radiusZ"/>, drawn from <paramref name="seed"/> to
    /// <paramref name="shape"/>.</summary>
    internal static Worm[] Build(ulong seed, Vector3 floorCenter, float radiusX, float radiusZ, in CrackShape shape)
    {
        var rng = new SplitMix64(seed);
        var count = rng.NextInt(shape.MinCount, shape.MaxCount + 1);
        var cracks = new Worm[count];
        for (var i = 0; i < count; i++)
        {
            var turn = shape.Spacing > 0f ? i * shape.Spacing : i * MathF.Tau / count;
            var start = shape.FirstYaw + turn + rng.NextFloat(-shape.YawJitter, shape.YawJitter);
            var yaw = start;
            var pitch = rng.NextFloat(-0.12f, 0.2f);
            var length = rng.NextInt(shape.MinLength, shape.MaxLength + 1);
            var radius = rng.NextFloat(shape.MinRadius, shape.MaxRadius);
            var at = floorCenter + new Vector3(MathF.Cos(yaw) * radiusX * shape.StartShare, 0f,
                MathF.Sin(yaw) * radiusZ * shape.StartShare);
            var nodes = new CaveNode[length];
            var min = new Vector3(float.MaxValue);
            var max = new Vector3(float.MinValue);
            for (var k = 0; k < length; k++)
            {
                var r = radius * (1f - 0.35f * k / length);
                nodes[k] = new CaveNode(at, r);
                min = Vector3.Min(min, at - new Vector3(r));
                max = Vector3.Max(max, at + new Vector3(r));
                at += new Vector3(MathF.Cos(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Sin(yaw) * MathF.Cos(pitch));
                if (at.Y < shape.MinY) at.Y = shape.MinY;
                yaw += rng.NextFloat(-shape.YawWander, shape.YawWander);
                yaw = Math.Clamp(yaw, start - shape.MaxDrift, start + shape.MaxDrift);
                pitch = Math.Clamp(pitch * 0.95f + rng.NextFloat(-0.08f, 0.08f), -shape.MaxPitch, shape.MaxPitch);
            }
            cracks[i] = new Worm(nodes, min, max);
        }
        return cracks;
    }
}
