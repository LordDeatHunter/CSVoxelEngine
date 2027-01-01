namespace VoxelEngine.WorldGen.Shrines;

/// <summary>A dart mask in a wall at (X, Y, Z), one row over the floor's first open cell, spitting along (DX, DZ).</summary>
public readonly record struct ShrineMask(int X, int Y, int Z, int DX, int DZ)
{
    /// <summary>Whether a toad tile at the cell lies in its row and so sets it off.</summary>
    internal bool IsSetOffBy(int x, int y, int z, int reach)
    {
        if (y != Y - 2) return false;
        var along = (x - X) * DX + (z - Z) * DZ;
        return along > 0 && along <= reach && (x - X) * DZ == (z - Z) * DX;
    }
}
