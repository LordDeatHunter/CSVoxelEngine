using System;

namespace VoxelEngine.Lod;

/// <summary>
/// Immutable logical tree layer of a region build. Instances share materials and the two
/// explicit tint lattices. Source ownership and proxy Y intervals are one entry per 16-block
/// tile; an empty interval means that tile has no tree even if its ground is present.
/// </summary>
public sealed class LodTreeBuild
{
    public static LodTreeBuild Empty { get; } = new([], [], null, [], [], []);

    internal LodTreeInstance[] Instances { get; }
    internal LodTreeMaterial[] Materials { get; }
    internal LodTreeTintLattice? Tint { get; }
    internal ulong[] GeneratedTiles { get; }
    internal int[] ProxyYMin { get; }
    internal int[] ProxyYMax { get; }

    internal int Count => Instances.Length;

    internal LodTreeBuild(LodTreeInstance[] instances, LodTreeMaterial[] materials,
        LodTreeTintLattice? tint, ulong[] generatedTiles, int[] proxyYMin, int[] proxyYMax)
    {
        if (proxyYMin.Length != proxyYMax.Length ||
            (proxyYMin.Length != 0 && proxyYMin.Length != 16 * 16 &&
             proxyYMin.Length != 8 * 8 && proxyYMin.Length != 4 * 4) ||
            generatedTiles.Length != (proxyYMin.Length + 63) / 64)
            throw new ArgumentException("Tree coverage must match the region's 16-block tiles.");
        Instances = instances;
        Materials = materials;
        Tint = tint;
        GeneratedTiles = generatedTiles;
        ProxyYMin = proxyYMin;
        ProxyYMax = proxyYMax;
    }

    /// <summary>
    /// The per-tile Y interval of the sky-layer instances (<see cref="LodTreeInstance.IsSky"/>), the companion of
    /// <see cref="ProxyYMin"/>/<see cref="ProxyYMax"/>, which hold the ground trees only. Derived from the instances
    /// themselves, so the wire carries nothing new; source-owned tiles stay empty like the ground ones.
    /// </summary>
    internal void SkyRanges(int originX, int originZ, out int[] min, out int[] max)
    {
        min = new int[ProxyYMin.Length];
        max = new int[ProxyYMin.Length];
        Array.Fill(min, int.MaxValue);
        Array.Fill(max, int.MinValue);
        if (min.Length == 0) return;
        var side = (int)MathF.Sqrt(min.Length);
        foreach (var tree in Instances)
        {
            if (!tree.IsSky) continue;
            var x0 = Math.Clamp((int)((long)tree.MinX - originX) >> 4, 0, side - 1);
            var x1 = Math.Clamp((int)((long)tree.MaxX - originX - 1) >> 4, 0, side - 1);
            var z0 = Math.Clamp((int)((long)tree.MinZ - originZ) >> 4, 0, side - 1);
            var z1 = Math.Clamp((int)((long)tree.MaxZ - originZ - 1) >> 4, 0, side - 1);
            for (var x = x0; x <= x1; x++)
            for (var z = z0; z <= z1; z++)
            {
                var i = x * side + z;
                if ((GeneratedTiles[i >> 6] & (1UL << (i & 63))) == 0) continue;
                min[i] = Math.Min(min[i], tree.BaseY);
                max[i] = Math.Max(max[i], tree.CrownTop);
            }
        }
    }
}
