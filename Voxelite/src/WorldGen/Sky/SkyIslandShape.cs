namespace VoxelEngine.WorldGen.Sky;

/// <summary>The form of an ordinary sky island (<see cref="SkyIslandShapes"/>).</summary>
public enum SkyIslandShape
{
    /// <summary>A gentle dome over a tapering cone; every small island.</summary>
    Dome,

    /// <summary>A flat top ending in a cliff, over a thick slab.</summary>
    Mesa,

    /// <summary>A tall peak rising from the middle.</summary>
    Spire,

    /// <summary>A ring: round a hole through the island, or round a basin.</summary>
    Crater,

    /// <summary>A dome cut into steps.</summary>
    Terraced,

    /// <summary>Three overlapping lobes rather than one round body.</summary>
    Lobed,

    /// <summary>A low top over a very deep, narrow root.</summary>
    Shard,

    /// <summary>A wooded rim ring round a lake: the basin inside it holds water up to a level the rim's inner half stands
    /// over, so the lake never spills (<see cref="SkyIslandShapes.TryGetColumn(in SkyIsland, int, int, out int, out int, out int)"/>).</summary>
    Lake,
}
