namespace VoxelEngine.WorldGen.Garden;

/// <summary>What closes a doorway of the garden (<see cref="GardenLink"/>), and so what opens it.</summary>
public enum GardenGateKind : byte
{
    /// <summary>Nothing: an open doorway.</summary>
    Open,
    /// <summary>A small key, any one of the shared ring's.</summary>
    Key,
    /// <summary>The solved puzzle of the room before it (<see cref="GardenLink.A"/>).</summary>
    Puzzle,
    /// <summary>The won fight of the room before it (<see cref="GardenLink.A"/>).</summary>
    Fight,
    /// <summary>Every room of its floor finished: the one gate over the way down.</summary>
    Symbol,
    /// <summary>The boss's death: the gate of the treasury behind its hall.</summary>
    Boss,
}
