namespace VoxelEngine.Config;

/// <summary>The shore field round the eye and the waves that run on it (<c>Effects/Water/Shores/</c>). How a fluid's waves go is its
/// block's <c>flow.waves</c>.</summary>
public static class ShoreConfig
{
    /// <summary>The waves fade out over these distances from the eye, inside the ground the field covers.</summary>
    public const float FadeNearBlocks = 60f;
    public const float FadeFarBlocks = 92f;

    /// <summary>How far over the land the sheet a wave spills lies.</summary>
    public const float SheetLiftBlocks = 0.02f;

    /// <summary>Milliseconds a frame the field may take to follow the world; one tile is always done.</summary>
    public const double BudgetMs = 0.5;

    /// <summary>Chunks above and below the eye's whose surfaces have waves.</summary>
    public const int ReachChunksY = 6;

    /// <summary>A body has waves by how roomy it is near the shore: half the distance from its widest part to the banks, and half
    /// a block more. None under the first (a pond 8 wide), whole from the second (a lake 15 wide).</summary>
    public const float RoomNone = 2.6f;
    public const float RoomFull = 4.2f;

    /// <summary>How much harder the waves come in full rain and in a full storm.</summary>
    public const float RainSwell = 0.15f;
    public const float StormSwell = 0.3f;
}
