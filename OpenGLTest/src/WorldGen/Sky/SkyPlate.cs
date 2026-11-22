namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The plate of a landmass at one column (<see cref="SkyPlates.At"/>): whether it is missing (open sky), how
/// far the column lies from the plate's border and from its site, and the plate's own shape, the same for
/// every column of the plate: the base height its top rises from and its underside hangs from, the height of
/// its hills, the depth of its keel, the half-width of the rift it keeps along its border, the height of its
/// peak (0 when it has none) and whether its top is terraced.
/// </summary>
internal readonly record struct SkyPlate(bool Missing, float Border, float SiteDistance, int BaseY, float Hills,
    float Depth, float Rift, float Peak, bool Plateau)
{
    /// <summary>The lowest cell the plate can reach, with the longest vine under its deepest stalactite.</summary>
    public int Floor => BaseY - SkyPlates.Down(Depth);

    /// <summary>The highest cell the plate's flora can reach over its highest top.</summary>
    public int Ceiling => BaseY + SkyPlates.Rise(Hills, Peak) + SkyIslandConfig.IslandFloraHeadroom;
}
