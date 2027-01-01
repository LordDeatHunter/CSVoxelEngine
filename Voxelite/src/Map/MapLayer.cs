using System;

namespace VoxelEngine.Map;

/// <summary>What a map layer looks at: the overworld's surface, the sky islands, or a slice under a roof.</summary>
public enum MapLayerKind : byte
{
    Surface,
    Sky,
    Cave,
}

/// <summary>
/// The vertical window the map scans each column through: from <see cref="TopY"/> down to <see cref="BottomY"/>
/// (inclusive), keeping the first map-visible cell. The surface and sky layers are fixed windows (their tiles are the
/// session's explored map): the sky is cut into tiers (<see cref="SkyAt"/>), each from a fixed height down to the cloud
/// slab, so a player sees the island under the feet and those below rather than one hundreds of blocks overhead. A cave
/// slice follows the eye in <see cref="MapConfig.CaveSliceStep"/> steps. GL-free.
/// </summary>
public readonly record struct MapLayer(MapLayerKind Kind, int TopY, int BottomY)
{
    /// <summary>The overworld from under the sky's cloud sea, over the highest summit (a great range stands through the
    /// clouds), down to the barrier: what open ground shows. The scanner looks through the clouds on the way.</summary>
    public static MapLayer Surface { get; } =
        new(MapLayerKind.Surface, SkyIslandConfig.CloudSeaBottomY - 1, WorldGenerationConfig.HellTopY + 1);

    /// <summary>The lowest sky tier: the sky's first band (up to <see cref="SkyIslandConfig.FirstStoreyTopY"/>), down to
    /// the top of the cloud slab, what a player on its islands sees; the explored sky map of a world saved before the
    /// tiers.</summary>
    public static MapLayer Sky { get; } = SkyTier(0);

    /// <summary>How many sky tiers there are: the first band's, then one every <see cref="MapConfig.SkyTierStep"/> up to
    /// the sky's top.</summary>
    public const int SkyTiers = 1 + (WorldGenerationConfig.SkyIslandTopY - SkyIslandConfig.FirstStoreyTopY + MapConfig.SkyTierStep - 1)
        / MapConfig.SkyTierStep;

    /// <summary>Sky tier <paramref name="tier"/> (0 the first band's): from its top, <see cref="MapConfig.SkyTierStep"/>
    /// over the one below and never over the sky's top, down to the cloud slab.</summary>
    public static MapLayer SkyTier(int tier) => new(MapLayerKind.Sky,
        Math.Min(SkyIslandConfig.FirstStoreyTopY + tier * MapConfig.SkyTierStep, WorldGenerationConfig.SkyIslandTopY),
        WorldGenerationConfig.CloudSlabTopY + 1);

    /// <summary>The sky tier for an eye at <paramref name="eyeY"/>: the lowest whose top lies at least
    /// <see cref="MapConfig.SkyTierHeadroom"/> over the eye, so the map shows the ground under the feet, its trees and
    /// what lies below, and nothing much higher.</summary>
    public static MapLayer SkyAt(float eyeY)
    {
        var need = (int)MathF.Floor(eyeY) + MapConfig.SkyTierHeadroom - SkyIslandConfig.FirstStoreyTopY;
        var tier = need <= 0 ? 0 : (need + MapConfig.SkyTierStep - 1) / MapConfig.SkyTierStep;
        return SkyTier(Math.Min(tier, SkyTiers - 1));
    }

    /// <summary>The sky tier whose top is <paramref name="topY"/>: false for any other height (a damaged save).</summary>
    public static bool TryGetSkyTier(int topY, out MapLayer layer)
    {
        for (var tier = 0; tier < SkyTiers; tier++)
        {
            layer = SkyTier(tier);
            if (layer.TopY == topY) return true;
        }

        layer = default;
        return false;
    }

    /// <summary>The cave slice for an eye at <paramref name="eyeY"/>: its top a little above the head, snapped up to
    /// the slice step (so it never drops under the eye), looking <see cref="MapConfig.CaveScanDepth"/> cells down.</summary>
    public static MapLayer CaveAt(float eyeY)
    {
        var top = (int)MathF.Floor(eyeY) + MapConfig.CaveSliceHeadroom;
        top += MathUtils.Mod(-top, MapConfig.CaveSliceStep);
        return new MapLayer(MapLayerKind.Cave, top, top - MapConfig.CaveScanDepth);
    }

    /// <summary>
    /// The layer for an eye at <paramref name="eyeY"/>: hell is all caverns, so it is always a slice; up among the
    /// sky islands it is the eye's sky tier (<see cref="SkyAt"/>); anywhere else a roof over the head (<paramref name="roofed"/>) means a slice
    /// and open ground means the surface.
    /// </summary>
    public static MapLayer For(float eyeY, bool roofed)
    {
        if (eyeY <= WorldGenerationConfig.HellTopY + 1) return CaveAt(eyeY);
        if (eyeY >= WorldGenerationConfig.SkyIslandBottomY - MapConfig.SkyLayerMargin) return SkyAt(eyeY);
        return roofed ? CaveAt(eyeY) : Surface;
    }
}
