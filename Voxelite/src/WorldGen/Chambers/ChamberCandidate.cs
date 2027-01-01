namespace VoxelEngine.WorldGen.Chambers;

/// <summary>
/// What one site cell rolls before its neighbors are asked: whether it holds a chamber that fits (rolled, under enough
/// cover, over the barrier, clear of an owned volcano and the jungle's tubes), and if so the main dome's floor center,
/// radius and height. A pure function of the cell and the seed; <see cref="ChamberSites"/> links candidates into sites.
/// </summary>
internal readonly record struct ChamberCandidate(bool Fits, float X, float FloorY, float Z, float Radius, float Height,
    ulong Hash)
{
    /// <summary>The cell holds no chamber.</summary>
    public static readonly ChamberCandidate None = new(false, 0f, 0f, 0f, 0f, 0f, 0UL);
}
