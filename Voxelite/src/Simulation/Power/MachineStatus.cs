namespace VoxelEngine.Simulation.Power;

/// <summary>
/// What a machine is doing, or waits for: the reason, and the item it is about (0 for none): the part it lacks, the stack no
/// recipe takes or what fell out on top, with how many it still needs of a missing part.
/// </summary>
public readonly record struct MachineStatus(MachineWait Wait, ushort ItemId = 0, int Count = 0)
{
    /// <summary>Whether the machine works, wherever what it makes ends up.</summary>
    public bool Works => Wait is MachineWait.Running or MachineWait.OutputFull or MachineWait.Spilling;
}
