namespace VoxelEngine.Config;

/// <summary>
/// The look and capacity of an ingot pile (<see cref="VoxelEngine.Simulation.Ingots.IngotPileManager"/>): layers of
/// <see cref="PerLayer"/> ingots side by side with a small gap, each layer turned 90 degrees from the one below.
/// </summary>
public static class IngotPileConfig
{
    /// <summary>Ingots lying side by side in one layer.</summary>
    public const int PerLayer = 3;

    /// <summary>Layers one cell holds.</summary>
    public const int Layers = 3;

    /// <summary>Most ingots one cell holds.</summary>
    public const int Capacity = PerLayer * Layers;

    /// <summary>Fewest and most ingots in a pile the world generated.</summary>
    public const int GeneratedMin = 3;
    public const int GeneratedMax = 6;

    /// <summary>Seconds between two looks for generated piles still to fill, and how many chunks round a player's each looks
    /// through, in every direction.</summary>
    public const float GeneratedScanSeconds = 0.5f;
    public const int GeneratedScanChunks = 3;

    /// <summary>Width of one ingot, in blocks.</summary>
    public const float IngotWidth = 8f / 32f;

    /// <summary>Thickness of one ingot, in blocks, matching block/ingot.</summary>
    public const float IngotHeight = 8f / 32f;

    /// <summary>Gap between two ingots of one layer, in blocks.</summary>
    public const float Gap = 2f / 32f;

    /// <summary>Height of a full pile, which the block's hitbox top matches.</summary>
    public const float FullHeight = Layers * IngotHeight;
}
