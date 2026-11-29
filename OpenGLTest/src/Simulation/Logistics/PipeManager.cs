using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// The item pipes (plans/TODO.md P-20): item pipes joined arm to arm form a network (<see cref="PipeNetworks"/>), and each
/// arm into a container is one of its ends, with that pipe side's role (<see cref="Ports"/>, a pipe's default delivers).
/// Every <see cref="PipeConfig.TransferSeconds"/> each end on a pulling side takes up to
/// <see cref="PipeConfig.ItemsPerTransfer"/> of the first stack in its chest that some other end takes, and hands them to
/// the delivering ends in turn (a chest, or a crusher or sawmill with a recipe for them). A machine pushes what it makes
/// into a pipe against a pushing side through <see cref="Deliver"/>. Items move at once; nothing travels inside a pipe,
/// so a client sees only the chests and the machines change. Authoritative side only; main thread only.
/// </summary>
public sealed class PipeManager
{
    private float _clock;
    private int _turn;

    /// <summary>Each pipe's side roles: which arms into a container take items out of it and which deliver into it.</summary>
    public SideRoles Ports { get; } = new(SideRoles.PipeDefault);

    /// <summary>One authoritative frame: every <see cref="PipeConfig.TransferSeconds"/>, finds the item pipes of the loaded
    /// chunks, forgets the side roles of pipes that are gone and runs one transfer along each network.</summary>
    public void Update(float deltaTime, ChunkManager chunks, ChestManager chests, MachineManager machines)
    {
        if (deltaTime <= 0f) return;
        _clock -= deltaTime;
        if (_clock > 0f) return;
        _clock = PipeConfig.TransferSeconds;
        var pipes = PipeNetworks.Pipes(chunks, PipeKind.Item);
        foreach (var cell in Ports.Cells.Where(c => chunks.ChunkAt(c.X, c.Y, c.Z) != null && !pipes.Contains(c)).ToList())
            Ports.Forget(cell);
        _turn++;
        var seen = new HashSet<(int X, int Y, int Z)>();
        foreach (var pipe in pipes)
        {
            if (seen.Contains(pipe)) continue;
            Transfer(PipeNetworks.EndsOf(pipe, chunks, seen), chunks, chests, machines);
        }
    }

    /// <summary>
    /// A machine at <paramref name="from"/> pushes <paramref name="count"/> of <paramref name="id"/> into the pipe at
    /// <paramref name="pipe"/>: they go to the delivering ends of its network in turn (never back into the machine), as
    /// many as they take; returns how many went. Nothing goes into a pipe whose side toward the machine is off or
    /// disabled.
    /// </summary>
    public int Deliver((int X, int Y, int Z) pipe, (int X, int Y, int Z) from, ushort id, int count, ChunkManager chunks,
        ChestManager chests, MachineManager machines)
    {
        var face = PipeNetworks.FaceToward(pipe, from);
        if (face < 0 || PipeShape.KindOf(chunks.GetBlockGlobal(pipe.X, pipe.Y, pipe.Z)) != PipeKind.Item
            || (PipeShape.ConnectionMaskAt(chunks, pipe.X, pipe.Y, pipe.Z) & 1 << face) == 0
            || Ports.RoleOf(pipe, face) == SideRole.Disabled)
            return 0;
        var ends = PipeNetworks.EndsOf(pipe, chunks, new HashSet<(int X, int Y, int Z)>());
        return Hand(ends.Where(e => e.Target != from && Ports.Pushes(e.Pipe, e.Face)).ToList(), id, count, chunks, chests,
            machines);
    }

    // Every pulling end of the network gives one stack's worth of something a delivering end takes
    private void Transfer(List<PipeEnd> ends, ChunkManager chunks, ChestManager chests, MachineManager machines)
    {
        var givers = ends.Where(e => Ports.Pulls(e.Pipe, e.Face)).ToList();
        if (givers.Count == 0) return;
        var takers = ends.Where(e => Ports.Pushes(e.Pipe, e.Face)).ToList();
        foreach (var giver in givers)
        {
            if (chests.Open(chunks, giver.Target.X, giver.Target.Y, giver.Target.Z) is not { } source) continue;
            var others = takers.Where(t => t.Target != giver.Target).ToList();
            if (others.Count == 0) continue;
            for (var slot = 0; slot < source.SlotCount; slot++)
            {
                var stack = source[slot];
                if (stack.IsEmpty || stack.Instance != null) continue;
                var moved = Hand(others, stack.Id, Math.Min(stack.Count, PipeConfig.ItemsPerTransfer), chunks, chests,
                    machines);
                if (moved <= 0) continue;
                source.Set(slot, stack with { Count = stack.Count - moved });
                break;
            }
        }
    }

    // Hands up to count of id to the takers, starting at a different one each transfer so they share
    private int Hand(List<PipeEnd> takers, ushort id, int count, ChunkManager chunks, ChestManager chests,
        MachineManager machines)
    {
        var left = count;
        for (var i = 0; i < takers.Count && left > 0; i++)
            left -= Take(takers[(i + _turn) % takers.Count].Target, id, left, chunks, chests, machines);
        return count - left;
    }

    // What the container at the cell takes of count units of id: a chest what fits, a crusher or a sawmill what it has a
    // recipe for and room
    private static int Take((int X, int Y, int Z) cell, ushort id, int count, ChunkManager chunks, ChestManager chests,
        MachineManager machines)
    {
        if (chests.Open(chunks, cell.X, cell.Y, cell.Z) is { } chest) return ChestTransfer.Place(chest, id, count);
        var kind = MachineManager.KindAt(chunks, cell);
        return kind is MachineKind.Crush or MachineKind.Saw ? machines.TryInsert(cell, kind, id, count) : 0;
    }
}
