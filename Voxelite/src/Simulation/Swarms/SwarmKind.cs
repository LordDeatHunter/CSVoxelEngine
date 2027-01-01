namespace VoxelEngine.Simulation.Swarms;

/// <summary>What a called swarm is made of. Sent as its byte.</summary>
public enum SwarmKind : byte
{
    /// <summary>Flies: the locust bow's.</summary>
    Locust = 0,

    /// <summary>Runs along the ground and up what it bites: the pharaoh's khopesh's.</summary>
    Scarab = 1,
}
