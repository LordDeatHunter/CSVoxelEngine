using System.Numerics;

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

    /// <summary>How far from the player's eye the magnifying glass tints the chests with a match gold and dims the others.</summary>
    public const float FilterBlocks = 24f;

    /// <summary>How much farther than <see cref="FilterBlocks"/> it looks for matches.</summary>
    public const float FilterMarginBlocks = 8f;

    /// <summary>The gold a chest with a match is drawn in, sRGB: its texture's brightness times this, the same in the
    /// dark, by a torch and in daylight (no light, sun, shadow or eye adaptation changes it).</summary>
    public static readonly Vector3 FilterGold = new(1f, 0.78f, 0.25f);

    /// <summary>How bright the gold is where the chest's texture is black, as a share of <see cref="FilterGold"/>; the
    /// rest scales with the texel's brightness, so the planks and the latch stay readable under the tint.</summary>
    public const float FilterGoldFloor = 0.15f;

    /// <summary>The share of its lit color (linear) a chest without a match keeps: clearly dimmer than a chest beside it, its
    /// texture still easy to read. It scales what every light together makes of the chest, so no lamp cancels it.</summary>
    public const float FilterDimmedLight = 0.5f;

    /// <summary>Seconds the gold and the dimming take to ease in or out.</summary>
    public const float FilterEaseSeconds = 0.25f;

    /// <summary>Seconds between two searches of the chests around a held glass.</summary>
    public const float FilterIntervalSeconds = 0.5f;

    /// <summary>Seconds the open chest panel waits for the server before it shows nothing (a client with no answer).</summary>
    public const float OpenTimeoutSeconds = 5f;
}
