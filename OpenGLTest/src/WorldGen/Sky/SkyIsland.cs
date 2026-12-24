namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// One accepted floating island (<see cref="SkyIslands.TryGetIsland"/>): its center and nominal radius (the
/// outline only ever wobbles inward of it), the base height its top rises from and its underside hangs
/// down from, the most its top rises over the base and its underside hangs under it (top detail and
/// stalactites aside), its <see cref="Shape"/> and a 0..1 <see cref="Variant"/> the shape reads (a lobed
/// island's turn, a crater's kind and width), and the <see cref="Storey"/> it belongs to (<see cref="SkyStoreys"/>; 0 the
/// first band).
/// </summary>
public readonly record struct SkyIsland(float CenterX, float CenterZ, float Radius, int BaseY, float Dome, float Depth,
    float Aspect = 0f, float Angle = 0f, float PlateBlocks = 0f, SkyIslandShape Shape = SkyIslandShape.Dome,
    float Variant = 0f, int Storey = 0)
{
    /// <summary>The lowest cell an ordinary island can reach: its underside, a stalactite and the longest vine.</summary>
    public int Floor => BaseY - 1 - (int)System.MathF.Ceiling(Depth + SkyIslandConfig.IslandStalactiteMax)
                        - SkyIslandConfig.SkyVineMaxLength;

    /// <summary>The highest cell an ordinary island's flora can reach over its highest top.</summary>
    public int Ceiling => BaseY + (int)System.MathF.Ceiling(Dome + SkyIslandConfig.IslandTopDetail + 0.5f)
                          + SkyIslandConfig.IslandFloraHeadroom;

    /// <summary>Whether this is a great landmass (<see cref="SkyLandmasses"/>) rather than an ordinary round island: its
    /// <see cref="Radius"/> is then the bounding radius, <see cref="Dome"/> the height of its hills before a plate scales
    /// them, <see cref="Depth"/> its keel likewise, <see cref="Aspect"/> the short-over-long ratio of its elliptical
    /// body, turned by <see cref="Angle"/>, and <see cref="PlateBlocks"/> the spacing of the plates it is shattered
    /// into (<see cref="SkyPlates"/>).</summary>
    public bool IsLandmass => Aspect > 0f;
}
