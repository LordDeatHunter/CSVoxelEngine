namespace VoxelEngine.Config;

/// <summary>How the sky's own harvest grows wild (<see cref="WorldGen.Sky.SkyHarvest"/>): wild millet and tea in clumps on
/// the islands, lantern pods under them.</summary>
public static class SkyHarvestConfig
{
    // The clumps: at most one per 2^shift-block cell, its center jittered inside the cell. Most cells of the sky are open air,
    // so the cells are small and most of them hold a clump.
    public const int CellShift = 5;
    public const int Jitter = 11;
    public const int Radius = 3;
    public const float EdgeDensity = 0.15f;

    public const int MilletMinMembers = 5;
    public const float MilletChance = 0.5f;

    /// <summary>Tea stands in smaller knots: a bush is a plant to come back to.</summary>
    public const int TeaMinMembers = 1;
    public const float TeaChance = 0.4f;
    public const float TeaEdgeDensity = 0.05f;

    /// <summary>One underside column in this many hangs a lantern pod, where no vine does: a light scatter to find.</summary>
    public const int PodRate = 90;
}
