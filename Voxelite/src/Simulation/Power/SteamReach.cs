namespace VoxelEngine.Simulation.Power;

/// <summary>How near steam a machine is (<see cref="SteamSupply"/>), each step closer than the one before: what the look-at
/// label names as missing. Written to the wire in two bits (<c>AlembicManager.WriteNet</c>).</summary>
public enum SteamReach : byte
{
    /// <summary>No boiler touches it or reaches it by pipe.</summary>
    NoBoiler,

    /// <summary>A boiler does, but its fire is out.</summary>
    Unlit,

    /// <summary>A lit boiler does, but it has no water.</summary>
    Dry,

    /// <summary>A lit boiler with water does.</summary>
    Steams,
}
