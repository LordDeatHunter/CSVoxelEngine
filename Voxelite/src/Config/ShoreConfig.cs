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
    /// a block more. None under the first (a pond 8 wide), whole from the second (a lake 15 wide). A fluid whose
    /// bodies are smaller has its own (<c>flow.waves.room</c>).</summary>
    public const float RoomNone = 2.6f;
    public const float RoomFull = 4.2f;

    /// <summary>How much harder the waves come in full rain and in a full storm.</summary>
    public const float RainSwell = 0.15f;
    public const float StormSwell = 0.3f;

    // The mark water leaves (ShoreMark.Damp); a fluid's flow.waves.mark changes what it names

    /// <summary>Ground a wave ran over dries in these shares of the time from wave to wave, the fastest patches and the slowest.
    /// Under 1, so it is dry before the shader forgets the wave.</summary>
    public const float DryFastest = 0.55f;
    public const float DrySlowest = 0.98f;

    /// <summary>How damp the ground at the edge stays between the waves (1 is just washed), and how many blocks in that reaches.</summary>
    public const float EdgeDamp = 0.6f;
    public const float EdgeDampBlocks = 0.6f;

    /// <summary>How much richer damp ground's color is, and how much of the sky the water on it mirrors at a graze.</summary>
    public const float DampRichness = 0.3f;
    public const float DampSheen = 0.5f;

    /// <summary>What just washed ground's color is multiplied by, in linear light; darker than ground under water
    /// (<see cref="SurfaceShadingConfig.WetDarken"/>), so it shows on gray stone.</summary>
    public const float DampDarken = 0.42f;
}
