using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// Where a station that throws its product out the moment it finishes sends it (a quern's crush, a work station's
/// finished work, a stump's split; plans/TODO.md P-20): into the item pipes against the station first
/// (<see cref="PipeManager.DeliverFromStation"/>, the pipes that pull from it before the others), and what none of them takes
/// drops as it always did. The one rule those stations share. Authoritative side only; main thread only.
/// </summary>
public sealed class StationOutput(ChunkManager chunks, ChestManager chests, PipeManager pipes, MachineManager machines)
{
    /// <summary>Throws <paramref name="count"/> of <paramref name="id"/> out of the station at <paramref name="cell"/>
    /// (any of its cells): the pipes take what they can, and <paramref name="drop"/> drops what they left, as one pile
    /// (the id and how many; never called for none).</summary>
    public void ThrowOut((int X, int Y, int Z) cell, ushort id, int count, Action<ushort, int> drop)
    {
        var left = count - pipes.DeliverFromStation(cell, id, count, chunks, chests, machines);
        if (left > 0) drop(id, left);
    }

    /// <summary>Throws out every (id, count) of <paramref name="items"/> in order, the product first, each as one throw
    /// above. False, throwing nothing, while the pipes take none of the product and lead to a station that would once it has
    /// room (<see cref="PipeManager.LeadsToFullStation"/>): the caller keeps its unit and tries again.</summary>
    public bool TryThrowOut((int X, int Y, int Z) cell, IEnumerable<(ushort Id, int Count)> items, Action<ushort, int> drop)
    {
        var product = true;
        foreach (var (id, count) in items)
        {
            var sent = pipes.DeliverFromStation(cell, id, count, chunks, chests, machines);
            if (product && sent == 0 && pipes.LeadsToFullStation(cell, id, chunks)) return false;
            product = false;
            if (count > sent) drop(id, count - sent);
        }
        return true;
    }
}
