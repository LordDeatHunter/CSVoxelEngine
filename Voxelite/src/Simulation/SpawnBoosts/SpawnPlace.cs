using System;

namespace VoxelEngine.Simulation.SpawnBoosts;

/// <summary>The kinds of place a player can stand in that boost some kinds' spawning around them
/// (<see cref="SpawnPlaces.Judge"/>); one player can be in several at once (a sandy shore is a shore too).</summary>
[Flags]
public enum SpawnPlace : byte
{
    None = 0,

    /// <summary>Surface water (the sea, a lake, a river) lies near the player's column.</summary>
    Shore = 1,

    /// <summary>The player is in or over the ocean's water.</summary>
    Ocean = 2,

    /// <summary>A shore with beach sand or gravel around the player.</summary>
    SandyShore = 4,

    /// <summary>The player stands inside a spider den.</summary>
    SpiderDen = 8,

    /// <summary>The player is in a bamboo forest or close to one.</summary>
    BambooForest = 16,
}
