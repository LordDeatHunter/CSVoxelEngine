using System;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// One chamber of an island's caves: its middle on its floor's level, its kind and the lobes its plan is made of, each an
/// ellipse under a dome. <see cref="Pillars"/> stand in a cavern.
/// </summary>
internal sealed record SkyCaveChamber(int X, int Y, int Z, SkyCaveKind Kind, float Height, SkyCaveChamber.Lobe[] Lobes,
    (float X, float Z, float Radius)[] Pillars)
{
    /// <summary>An ellipse at an offset from the middle, turned, with the share of the chamber's height it rises to.</summary>
    internal readonly record struct Lobe(float X, float Z, float Long, float Short, float Cos, float Sin, float High);

    /// <summary>The farthest any lobe reaches from the middle.</summary>
    internal float Radius { get; } = ReachOf(Lobes);

    /// <summary>The height over the level at an offset from the middle, 0 outside, and how near the wall that is, 1 at it.</summary>
    internal (float Height, float Share) At(float dx, float dz, float wobble)
    {
        float height = 0f, nearest = 1f;
        // A low hall keeps its height nearly to the wall, a pocket is round
        var edge = Kind == SkyCaveKind.Cavern ? 4.5f : Kind == SkyCaveKind.Fissure ? 1.6f : 2.4f;
        foreach (ref readonly var lobe in Lobes.AsSpan())
        {
            float x = dx - lobe.X, z = dz - lobe.Z;
            var along = (x * lobe.Cos + z * lobe.Sin) / lobe.Long;
            var across = (z * lobe.Cos - x * lobe.Sin) / lobe.Short;
            var share = MathF.Sqrt(along * along + across * across) / wobble;
            if (share >= 1f) continue;
            nearest = MathF.Min(nearest, share);
            height = MathF.Max(height, Height * lobe.High * MathF.Sqrt(1f - MathF.Pow(share, edge)));
        }

        return (height, nearest);
    }

    /// <summary>Whether a column lies within the chamber's reach.</summary>
    internal bool Holds(int x, int z) => (x - X) * (x - X) + (z - Z) * (z - Z) <= Radius * Radius;

    private static float ReachOf(Lobe[] lobes)
    {
        var reach = 0f;
        foreach (ref readonly var lobe in lobes.AsSpan())
            reach = MathF.Max(reach, MathF.Sqrt(lobe.X * lobe.X + lobe.Z * lobe.Z) + MathF.Max(lobe.Long, lobe.Short));
        return reach;
    }
}
