namespace VoxelEngine.Interaction;

/// <summary>What an <see cref="OrbTableMove"/> does at an orb table.</summary>
public enum OrbTableAction : byte
{
    /// <summary>Sets the aspect it takes, or none.</summary>
    Pick,

    /// <summary>Starts infusing one orb.</summary>
    Infuse,

    /// <summary>Stops the infusion; the orb keeps its gas.</summary>
    Stop,

    /// <summary>Empty orbs from the inventory onto it.</summary>
    PutEmpties,

    /// <summary>A partly filled orb from the inventory onto it.</summary>
    PutPartial,

    /// <summary>Its waiting empty orbs into the inventory.</summary>
    TakeEmpties,

    /// <summary>The orb standing on it, with its gas, into the inventory.</summary>
    TakePartial,

    /// <summary>Filled orbs waiting for its pipe into the inventory.</summary>
    TakeFilled,
}
