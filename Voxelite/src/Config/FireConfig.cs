namespace VoxelEngine.Config;

/// <summary>Tuning of burning blocks (<c>Simulation/Fire/BlockFireManager</c>) and of what burns by default
/// (<c>Content/Blocks/BurnRules</c>).</summary>
public static class FireConfig
{
    /// <summary>How easily a spreading fire lights wood that names no number of its own.</summary>
    public const float WoodCatch = 0.55f;

    /// <summary>Seconds a block of wood burns, on average.</summary>
    public const float WoodBurnSeconds = 30f;

    /// <summary>The chance burnt wood leaves an ash.</summary>
    public const float WoodAshChance = 1f;

    /// <summary>How easily a spreading fire lights kindling (a leaf, a plant, cloth).</summary>
    public const float KindlingCatch = 0.85f;

    /// <summary>Seconds kindling burns, on average.</summary>
    public const float KindlingBurnSeconds = 4f;

    /// <summary>A cell burns for its block's seconds times a draw between this and <see cref="BurnSpreadMax"/>.</summary>
    public const float BurnSpreadMin = 0.7f;

    /// <summary>See <see cref="BurnSpreadMin"/>.</summary>
    public const float BurnSpreadMax = 1.3f;

    /// <summary>Seconds between two fire ticks of the burning cells: the fire's own draw, far faster than the random
    /// tick's 85 s a cell, so a log lasts half a minute and a leaf a few seconds.</summary>
    public const float TickSeconds = 0.5f;

    /// <summary>The chance one fire tick of a cell tries to spread (to one cell in reach), under a clear sky.</summary>
    public const float SpreadChance = 0.3f;

    /// <summary>How many cells in its reach one spread attempt looks at for something that burns.</summary>
    public const int SpreadTries = 4;

    /// <summary>How many times a fire may hand itself on, counted from the strike: each cell it lights carries one
    /// less, and a cell with none left burns out without spreading. What keeps a careless strike to a few trees.</summary>
    public const int StartVigor = 9;

    /// <summary>The vigor of a fire a spell or a burning body lights: it takes kindling only and goes less far.</summary>
    public const int TameVigor = 5;

    /// <summary>The spread chance falls off with the vigor a cell has left, down to this share of it at the last one.</summary>
    public const float LastVigorSpread = 0.35f;

    /// <summary>The most cells that may burn at once in one chunk column; a fire reaching it spreads no further there.</summary>
    public const int MaxCellsPerColumn = 96;

    /// <summary>The most cells that may burn at once in the whole world.</summary>
    public const int MaxCells = 1536;

    /// <summary>The chance a tick puts out a cell under open sky in full rain (scaled by how hard it rains there).</summary>
    public const float RainDouseChance = 0.05f;

    /// <summary>A storm's extra douse chance on top of the rain's.</summary>
    public const float StormDouseChance = 0.08f;

    /// <summary>The share of its spread chance a fire under open sky keeps in full rain; a storm takes the rest too.</summary>
    public const float RainSpreadFactor = 0.25f;

    /// <summary>Seconds the small flame a strike leaves on a block that does not burn lasts.</summary>
    public const float SparkSeconds = 3.5f;

    /// <summary>How far under a body's feet a burning block still burns it (standing on a burning slab or stair).</summary>
    public const float BodyReach = 0.35f;

    /// <summary>The most burning cells the heat field and the climate count each frame (the nearest are not sought:
    /// a fire larger than this warms no more for it).</summary>
    public const int MaxHeatCells = 256;

    /// <summary>The most point lights burning blocks add to a frame, one for each cluster nearest the eye.</summary>
    public const int MaxLights = 4;

    /// <summary>Burning cells this close (blocks) share one point light.</summary>
    public const float LightClusterBlocks = 5f;

    /// <summary>How far from the eye burning cells are drawn and throw particles.</summary>
    public const float DrawDistance = 96f;

    /// <summary>The most burning cells drawn at once (the nearest loaded ones win past it).</summary>
    public const int MaxDrawnCells = 768;

    /// <summary>Embers a second off each burning cell near the eye, and smoke puffs.</summary>
    public const float EmbersPerCellSecond = 0.6f;

    /// <summary>See <see cref="EmbersPerCellSecond"/>.</summary>
    public const float SmokePerCellSecond = 0.5f;

    /// <summary>The most ember and smoke particles all burning cells spawn in one second, however many burn.</summary>
    public const float MaxParticlesPerSecond = 90f;
}
