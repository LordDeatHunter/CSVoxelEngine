namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// One accepted big-boulder cluster (<see cref="BigBoulders"/>): every cell its rocks own in world coordinates, each with
/// its block and whether it lies above its own column's ground (<see cref="AboveGround"/>: written into air, leaves or
/// water) or at or under it (written over the soil, never into a cave's air or a fluid), and the columns its rocks cover
/// widened by <see cref="BoulderConfig.BigBoulderClearance"/> (<see cref="Keeps"/>), the mask trunks and logs keep off.
/// Immutable and a pure function of its cell and the seed, so it is safe in the verdict cache and every chunk it
/// reaches stamps the same cells. <see cref="None"/> is "no boulder".
/// </summary>
internal sealed class BoulderSite
{
    internal static readonly BoulderSite None = new([], [], [], [], [], 0, 0, 0, []);

    internal readonly int[] X;
    internal readonly int[] Y;
    internal readonly int[] Z;
    internal readonly ushort[] Block;
    internal readonly bool[] AboveGround;

    /// <summary>The cells' bounding box.</summary>
    internal readonly int MinX, MaxX, MinY, MaxY, MinZ, MaxZ;

    // The kept-clear mask: a square of KeepSize columns whose corner is (KeepX0, KeepZ0)
    private readonly int _keepX0, _keepZ0, _keepSize;
    private readonly bool[] _keep;

    internal BoulderSite(int[] x, int[] y, int[] z, ushort[] block, bool[] aboveGround, int keepX0, int keepZ0,
        int keepSize, bool[] keep)
    {
        X = x;
        Y = y;
        Z = z;
        Block = block;
        AboveGround = aboveGround;
        _keepX0 = keepX0;
        _keepZ0 = keepZ0;
        _keepSize = keepSize;
        _keep = keep;
        MinX = MinY = MinZ = int.MaxValue;
        MaxX = MaxY = MaxZ = int.MinValue;
        for (var i = 0; i < x.Length; i++)
        {
            if (x[i] < MinX) MinX = x[i];
            if (x[i] > MaxX) MaxX = x[i];
            if (y[i] < MinY) MinY = y[i];
            if (y[i] > MaxY) MaxY = y[i];
            if (z[i] < MinZ) MinZ = z[i];
            if (z[i] > MaxZ) MaxZ = z[i];
        }
    }

    internal bool Exists => X.Length > 0;

    /// <summary>The number of cells.</summary>
    internal int Count => X.Length;

    /// <summary>Whether column (x, z) lies within <see cref="BoulderConfig.BigBoulderClearance"/> of a column a rock
    /// covers.</summary>
    internal bool Keeps(int x, int z)
    {
        int ix = x - _keepX0, iz = z - _keepZ0;
        return (uint)ix < (uint)_keepSize && (uint)iz < (uint)_keepSize && _keep[ix * _keepSize + iz];
    }
}
