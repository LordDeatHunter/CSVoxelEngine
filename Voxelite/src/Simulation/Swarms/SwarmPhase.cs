namespace VoxelEngine.Simulation.Swarms;

/// <summary>What a swarm is about. Sent as its byte.</summary>
public enum SwarmPhase : byte
{
    /// <summary>Streaming after the arrow it was called with.</summary>
    Follow = 0,

    /// <summary>On its way to a prey, or circling while there is none.</summary>
    Hunt = 1,

    /// <summary>All over its prey, biting.</summary>
    Feed = 2,

    /// <summary>Scattering; it is gone in a moment.</summary>
    Fade = 3,
}
