using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// One accepted floating island (<see cref="SkyIslands"/>): its center and bounding radius, no land lying farther out, the
/// base height its top rises from and its underside hangs down from, and the <see cref="Storey"/> it belongs to
/// (<see cref="SkyStoreys"/>; 0 the first band). An island of a Dynamic world has a <see cref="Plan"/>, whose built body
/// (<see cref="SkyIslandPlan.Body"/>) is its land; a Legacy world's has the most its top rises over the base and its
/// underside hangs under it (top detail and stalactites aside), its <see cref="Shape"/> and a 0..1 <see cref="Variant"/>
/// the shape reads (a lobed island's turn, a crater's kind and width).
/// </summary>
public readonly record struct SkyIsland(float CenterX, float CenterZ, float Radius, int BaseY, float Dome, float Depth,
    float Aspect = 0f, float Angle = 0f, float PlateBlocks = 0f, SkyIslandShape Shape = SkyIslandShape.Dome,
    float Variant = 0f, int Storey = 0, SkyIslandPlan? Plan = null)
{
    /// <summary>The organic island of <paramref name="plan"/>.</summary>
    internal static SkyIsland Of(SkyIslandPlan plan) => new(plan.X + 0.5f, plan.Z + 0.5f, plan.Radius, plan.Y, plan.Rise, plan.Drop,
        Storey: SkyStoreys.OfHeight(plan.Y), Plan: plan);

    /// <summary>The lowest cell a Legacy world's island can reach: its underside, a stalactite and the longest vine.</summary>
    public int Floor => BaseY - 1 - (int)System.MathF.Ceiling(Depth + SkyIslandConfig.IslandStalactiteMax)
                        - SkyIslandConfig.SkyVineMaxLength;

    /// <summary>The highest cell a Legacy world's island's flora can reach over its highest top.</summary>
    public int Ceiling => BaseY + (int)System.MathF.Ceiling(Dome + SkyIslandConfig.IslandTopDetail + 0.5f)
                          + SkyIslandConfig.IslandFloraHeadroom;

    /// <summary>Whether this is a great landmass (<see cref="SkyLandmasses"/>) rather than an ordinary round island: its
    /// <see cref="Radius"/> is then the bounding radius, <see cref="Dome"/> the height of its hills before a plate scales
    /// them, <see cref="Depth"/> its keel likewise, <see cref="Aspect"/> the short-over-long ratio of its elliptical
    /// body, turned by <see cref="Angle"/>, and <see cref="PlateBlocks"/> the spacing of the plates it is shattered
    /// into (<see cref="SkyPlates"/>).</summary>
    public bool IsLandmass => Aspect > 0f;

    /// <summary>Whether a lake lies on it.</summary>
    public bool HasLake => Plan is { } plan ? plan.Body.Feature == SkyIslandFeature.Lake : Shape == SkyIslandShape.Lake;
}
