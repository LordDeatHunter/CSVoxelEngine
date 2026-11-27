using System;

namespace VoxelEngine.WorldGen.Hell;

/// <summary>
/// Where hell's layers lie (plans/LAYERS.md): layer 0 starts at <see cref="WorldGenerationConfig.HellTopY"/>
/// and each layer down is <see cref="WorldGenerationConfig.HellLayerHeightPerLayer"/> taller than the one
/// above it, from <see cref="WorldGenerationConfig.HellLayerTopHeightBlocks"/> up to
/// <see cref="WorldGenerationConfig.HellLayerMaxHeightBlocks"/>, forever. Every layer is a cavern pocket over
/// a <see cref="WorldGenerationConfig.HellSlabThicknessBlocks"/> slab. Pure integer math with no content
/// dependency, so the GL-free fog (<c>LayerClimate</c>) and the generators share one definition.
/// </summary>
public static class HellLayers
{
    private const int TopHeight = WorldGenerationConfig.HellLayerTopHeightBlocks;
    private const int PerLayer = WorldGenerationConfig.HellLayerHeightPerLayer;
    private const int MaxHeight = WorldGenerationConfig.HellLayerMaxHeightBlocks;
    private const int Slab = WorldGenerationConfig.HellSlabThicknessBlocks;

    /// <summary>The first layer that is <see cref="WorldGenerationConfig.HellLayerMaxHeightBlocks"/> tall.</summary>
    private const int CapLayer = PerLayer <= 0 ? 0 : (MaxHeight - TopHeight + PerLayer - 1) / PerLayer;

    /// <summary>The tallest pocket of any layer, for buffers sized to a pocket.</summary>
    public const int MaxPocketHeight = MaxHeight - Slab;

    // How far under HellTopY each layer up to CapLayer starts (Depths[CapLayer] is the capped layers' origin)
    private static readonly int[] Depths = BuildDepths();

    private static int[] BuildDepths()
    {
        var depths = new int[CapLayer + 1];
        for (var i = 1; i <= CapLayer; i++) depths[i] = depths[i - 1] + Height(i - 1);
        return depths;
    }

    /// <summary>How tall <paramref name="layer"/> is, pocket and slab.</summary>
    public static int Height(int layer) => Math.Min(MaxHeight, TopHeight + PerLayer * layer);

    /// <summary>Rows of open cavern at the top of <paramref name="layer"/>, above its slab.</summary>
    public static int PocketHeight(int layer) => Height(layer) - Slab;

    /// <summary>How far under <see cref="WorldGenerationConfig.HellTopY"/> <paramref name="layer"/>'s top row lies.</summary>
    private static int DepthOf(int layer) =>
        layer <= CapLayer ? Depths[layer] : Depths[CapLayer] + (layer - CapLayer) * MaxHeight;

    /// <summary>The world y of <paramref name="layer"/>'s top row.</summary>
    public static int Top(int layer) => WorldGenerationConfig.HellTopY - DepthOf(layer);

    /// <summary>The world y of <paramref name="layer"/>'s bottom row (the slab's last).</summary>
    public static int Bottom(int layer) => Top(layer) - Height(layer) + 1;

    /// <summary>The hell layer world y lies in: 0 right under the barrier, one more each layer down, -1 above hell.</summary>
    public static int LayerIndex(int y)
    {
        var depth = WorldGenerationConfig.HellTopY - y;
        if (depth < 0) return -1;
        var capped = Depths[CapLayer];
        if (depth >= capped) return CapLayer + (depth - capped) / MaxHeight;

        var layer = 0;
        while (Depths[layer + 1] <= depth) layer++;
        return layer;
    }

    /// <summary>How many rows below its layer's top a hell row lies: under <see cref="PocketHeight"/> in the
    /// pocket, the rest in the slab. Only meaningful in hell.</summary>
    public static int DepthInLayer(int y) => WorldGenerationConfig.HellTopY - y - DepthOf(LayerIndex(y));
}
