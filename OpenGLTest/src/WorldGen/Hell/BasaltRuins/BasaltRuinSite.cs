using System;
using VoxelEngine.WorldGen.Structures.Rooms;

namespace VoxelEngine.WorldGen.Hell.BasaltRuins;

/// <summary>
/// One accepted basalt ruin: its room <see cref="Layout"/> centered on column (<see cref="CenterX"/>, <see cref="CenterZ"/>)
/// of hell <see cref="Layer"/>, the layout's row 0 (the ground floor's floor) at world <see cref="FloorY"/>, and the
/// <see cref="Hash"/> every collapse roll derives from. Immutable.
/// </summary>
public sealed record BasaltRuinSite(int CenterX, int CenterZ, int Layer, int FloorY, ulong Hash, RoomLayout Layout)
{
    /// <summary>The layer's top row; no cell of the ruin lies above it.</summary>
    public int LayerTop => WorldGenerationConfig.HellTopY - Layer * WorldGenerationConfig.HellLayerPeriodBlocks;

    /// <summary>The lowest row the ruin may write: its foundation's reach, kept inside the layer.</summary>
    public int BottomY => Math.Max(FloorY - WorldFeatureConfig.BasaltRuinFoundationDepth,
        LayerTop - WorldGenerationConfig.HellLayerPeriodBlocks + 1);

    /// <summary>The highest row the ruin may write: its top ceiling, kept inside the layer.</summary>
    public int TopY => Math.Min(FloorY + Layout.Height - 1, LayerTop);

    /// <summary>The footprint's world bounds, inclusive.</summary>
    public int MinX => CenterX + Layout.MinX;

    /// <inheritdoc cref="MinX"/>
    public int MaxX => CenterX + Layout.MaxX;

    /// <inheritdoc cref="MinX"/>
    public int MinZ => CenterZ + Layout.MinZ;

    /// <inheritdoc cref="MinX"/>
    public int MaxZ => CenterZ + Layout.MaxZ;
}
