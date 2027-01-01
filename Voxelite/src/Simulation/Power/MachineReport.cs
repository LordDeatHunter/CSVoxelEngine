using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;

namespace VoxelEngine.Simulation.Power;

/// <summary>What the chests against one side of a machine hold: how many slots they have and every filled one.</summary>
public sealed record SideStock(int SlotCount, IReadOnlyList<(ushort Id, int Count)> Slots)
{
    public static readonly SideStock None = new(0, []);

    /// <summary>The most slots one side reports: four of the biggest chests, a 2x2 face of them.</summary>
    public const int MaxSlots = 4 * ChestConfig.MaxSlots;
}

/// <summary>
/// What only the authoritative side knows about a machine and its screen shows: what it waits for
/// (<see cref="MachineManager.StatusAt"/>) and what the chests against its working sides hold
/// (<see cref="SideRoles.Faces"/> order). Singleplayer takes it here; a client whose player has the screen open is sent it.
/// </summary>
public sealed record MachineReport((int X, int Y, int Z) Cell, MachineStatus Status, IReadOnlyList<SideStock> Sides)
{
    public static MachineReport Of((int X, int Y, int Z) cell, MachineManager machines, ChunkManager chunks, ChestManager chests)
    {
        var sides = new SideStock[SideRoles.Faces.Length];
        for (var face = 0; face < sides.Length; face++)
            sides[face] = machines.Ports.RoleOf(cell, face) == SideRole.Disabled
                ? SideStock.None
                : StockAt(cell, face, chunks, chests);
        return new MachineReport(cell, machines.StatusAt(cell), sides);
    }

    private static SideStock StockAt((int X, int Y, int Z) cell, int face, ChunkManager chunks, ChestManager chests)
    {
        var count = 0;
        var filled = new List<(ushort Id, int Count)>();
        foreach (var (_, at) in MachineSides.Against(chunks, cell, face))
        {
            if (chests.Open(chunks, at.X, at.Y, at.Z) is not { } chest || count + chest.SlotCount > SideStock.MaxSlots) continue;
            count += chest.SlotCount;
            for (var slot = 0; slot < chest.SlotCount; slot++)
                if (!chest[slot].IsEmpty) filled.Add((chest[slot].Id, chest[slot].Count));
        }
        return count == 0 ? SideStock.None : new SideStock(count, filled);
    }
}
