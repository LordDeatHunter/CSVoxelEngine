namespace VoxelEngine.WorldGen.Uplands;

/// <summary>
/// One accepted hill outcrop (<see cref="HillOutcrops"/>): its center column, the ground it stands on, its widest
/// horizontal reach from the center and every cell it owns in world coordinates, each with its block and whether it
/// lies above its own column's ground (<see cref="AboveGround"/>: written into air only) or at or under it (written
/// over the soil, never into a cave's air). Immutable and a pure function of its cell and the seed, so it is safe in
/// the verdict cache and every chunk it reaches stamps the same cells. <see cref="None"/> is "no outcrop".
/// </summary>
internal sealed class OutcropSite
{
    internal static readonly OutcropSite None = new(false, 0, 0, 0, 0f, [], [], [], [], []);

    internal readonly bool Exists;
    internal readonly int CenterX;
    internal readonly int CenterZ;

    /// <summary>The center column's ground height (its top solid block's y).</summary>
    internal readonly int GroundY;

    /// <summary>The farthest any cell's column lies from the center column (blocks, Euclidean).</summary>
    internal readonly float Radius;

    internal readonly int[] X;
    internal readonly int[] Y;
    internal readonly int[] Z;
    internal readonly ushort[] Block;
    internal readonly bool[] AboveGround;

    /// <summary>The cells' bounding box.</summary>
    internal readonly int MinX, MaxX, MinY, MaxY, MinZ, MaxZ;

    internal OutcropSite(bool exists, int centerX, int centerZ, int groundY, float radius, int[] x, int[] y, int[] z,
        ushort[] block, bool[] aboveGround)
    {
        Exists = exists;
        CenterX = centerX;
        CenterZ = centerZ;
        GroundY = groundY;
        Radius = radius;
        X = x;
        Y = y;
        Z = z;
        Block = block;
        AboveGround = aboveGround;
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

    /// <summary>The number of cells.</summary>
    internal int Count => X.Length;
}
