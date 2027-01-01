namespace VoxelEngine.Simulation.Fishing;

/// <summary>How a <see cref="FishingMinigame"/> stands: still on, or how it ended.</summary>
public enum FishingOutcome : byte
{
    /// <summary>The fish is on the hook and the game runs.</summary>
    Playing = 0,

    /// <summary>The catch filled: the fish is landed.</summary>
    Caught = 1,

    /// <summary>The marker left the bar: the line snapped and the fish is spooked.</summary>
    Snapped = 2,

    /// <summary>The marker stayed out of the zone too long: the fish got away spooked.</summary>
    Escaped = 3,
}
