namespace VoxelEngine.Config;

/// <summary>Chest tuning: the biggest chest a block may declare and how much one slot holds.</summary>
public static class ChestConfig
{
    /// <summary>The most slots a chest block may declare.</summary>
    public const int MaxSlots = 54;

    /// <summary>The most units of a stackable one chest slot holds.</summary>
    public const int MaxStack = 999;

    /// <summary>How many chests the stations file and the network snapshot may carry.</summary>
    public const int MaxChests = 4096;

    /// <summary>How far from the player's eye STACK TO NEARBY CHESTS reaches.</summary>
    public const float NearbyBlocks = 12f;

    /// <summary>The most characters a magnifying glass's search term holds.</summary>
    public const int FilterMaxLength = 32;

    /// <summary>How far from the player's eye the magnifying glass darkens the chests without a match.</summary>
    public const float FilterBlocks = 24f;

    /// <summary>How much farther than <see cref="FilterBlocks"/> it looks for matches.</summary>
    public const float FilterMarginBlocks = 8f;

    /// <summary>The share of its light a chest without a match keeps.</summary>
    public const float FilteredLight = 0.12f;

    /// <summary>Seconds the darkening takes to ease in or out.</summary>
    public const float FilterEaseSeconds = 0.25f;

    /// <summary>Seconds between two searches of the chests around a held glass.</summary>
    public const float FilterIntervalSeconds = 0.5f;

    /// <summary>Seconds the open chest panel waits for the server before it shows nothing (a client with no answer).</summary>
    public const float OpenTimeoutSeconds = 5f;
}
