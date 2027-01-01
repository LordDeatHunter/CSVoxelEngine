using System;

namespace VoxelEngine.WorldGen.Spires;

/// <summary>
/// One accepted cluster of funky spires (<see cref="SpireSites"/>): its <see cref="Forms"/> and their joint world box.
/// When the cluster stands by a river or lake and rolled a fall, <see cref="HasFall"/> is set and form 0 is the horn
/// that leans out over the water along the cardinal step (<see cref="FallDirX"/>, <see cref="FallDirZ"/>);
/// <see cref="SpireFalls"/> judges the fall itself on the real columns. Immutable once built.
/// </summary>
internal sealed class SpireCluster
{
    /// <summary>The verdict of a cell with no cluster.</summary>
    internal static readonly SpireCluster None = new(0f, 0f, [], false, 0, 0);

    /// <summary>The cluster's center, round which its forms stand and from which water is looked for.</summary>
    internal readonly float CenterX, CenterZ;

    internal readonly SweptForm[] Forms;
    internal readonly bool HasFall;
    internal readonly int FallDirX;
    internal readonly int FallDirZ;
    internal readonly int MinX, MinZ, MaxX, MaxZ;

    internal SpireCluster(float centerX, float centerZ, SweptForm[] forms, bool hasFall, int fallDirX, int fallDirZ)
    {
        CenterX = centerX;
        CenterZ = centerZ;
        Forms = forms;
        HasFall = hasFall;
        FallDirX = fallDirX;
        FallDirZ = fallDirZ;
        MinX = MinZ = int.MaxValue;
        MaxX = MaxZ = int.MinValue;
        foreach (var form in forms)
        {
            var (a, b, c, d) = form.Box;
            MinX = Math.Min(MinX, a);
            MinZ = Math.Min(MinZ, b);
            MaxX = Math.Max(MaxX, c);
            MaxZ = Math.Max(MaxZ, d);
        }
    }

    internal bool Accepted => Forms.Length > 0;

    /// <summary>Whether the cluster's box meets the inclusive world box.</summary>
    internal bool Meets(int minX, int minZ, int maxX, int maxZ) =>
        Accepted && MaxX >= minX && MinX <= maxX && MaxZ >= minZ && MinZ <= maxZ;
}
