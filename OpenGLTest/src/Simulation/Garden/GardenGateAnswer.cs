namespace VoxelEngine.Simulation.Garden;

/// <summary>What a gate answers the hand on it (<see cref="GardenManager.UseGate"/>).</summary>
public enum GardenGateAnswer
{
    /// <summary>A key of the ring turns in it: it opens.</summary>
    Unlocked,
    /// <summary>It is opening already.</summary>
    Opening,
    /// <summary>The floor's ring holds no key.</summary>
    NeedsKey,
    /// <summary>The puzzle before it is unsolved.</summary>
    NeedsPuzzle,
    /// <summary>The fight before it is not won, or the thorn vines of a running one bar the way.</summary>
    NeedsFight,
    /// <summary>A room of the floor is unfinished.</summary>
    NeedsFloor,
    /// <summary>The garden's boss lives.</summary>
    NeedsBoss,
}
