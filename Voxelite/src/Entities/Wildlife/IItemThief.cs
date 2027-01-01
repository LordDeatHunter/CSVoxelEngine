using System.Numerics;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// An animal that steals loose items (the crow, the seagull): the manager sends each one that
/// <see cref="WantsPrize"/> after the nearest dropped item within its <see cref="ThiefRangeBlocks"/>, calls it off a
/// prize somebody else took (or one it no longer <see cref="HoldsToPrize"/>), and takes the item out of the world
/// once the thief has it in reach.
/// </summary>
public interface IItemThief
{
    /// <summary>Where the thief is.</summary>
    Vector3 Position { get; }

    /// <summary>The dropped item it is after, or null.</summary>
    ItemDrop? Prize { get; }

    /// <summary>Whether it is free to go after a new prize.</summary>
    bool WantsPrize { get; }

    /// <summary>Whether it still means to take the prize it is after (a crow somebody hurt has other business).</summary>
    bool HoldsToPrize { get; }

    /// <summary>How far off (blocks) a loose item draws it.</summary>
    float ThiefRangeBlocks { get; }

    /// <summary>Whether it is close enough to its prize to take it.</summary>
    bool PrizeInReach { get; }

    /// <summary>Sets it on <paramref name="drop"/>, or off its errand with null.</summary>
    void SetPrize(ItemDrop? drop);

    /// <summary>It has taken its prize: the errand ends and the next waits out its cooldown.</summary>
    void FinishErrand();
}
