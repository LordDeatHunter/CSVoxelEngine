using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// The item pipes (plans/TODO.md P-20): item pipes joined arm to arm form a network (<see cref="PipeNetworks"/>), and each
/// arm into a container is one of its ends, with that pipe side's role and port (<see cref="Ports"/>, a pipe's default
/// delivers, on the auto port). Every <see cref="PipeConfig.TransferSeconds"/> each end on a pulling side takes up to
/// <see cref="PipeConfig.ItemsPerTransfer"/> of the first stack in its chest that some other end takes, or everything
/// waiting at its station's out-port (the side's port, or on auto each out-port in turn; what no end takes falls out on
/// top of the station, or stays on an orb table), and hands them to the delivering ends in turn: a chest, a stamp mill or sawmill with a recipe for
/// them, or a station's in-port (the side's, or on auto the first that takes them, <see cref="StationPorts"/>). A machine
/// pushes what it makes into a pipe against a pushing side through <see cref="Deliver"/>. Items move at once; nothing
/// travels inside a pipe, so a client sees only the chests, machines and stations change. A station that throws its product
/// out as it finishes (a quern, a work station, a stump) hands it in through <see cref="DeliverFromStation"/>.
/// Authoritative side only; main thread only. Built without <paramref name="stations"/> (a test's), it reaches no station.
/// </summary>
public sealed class PipeManager(StationPorts? stations = null)
{
    private readonly List<ushort> _pulled = [];
    private readonly PipeSweep _sweep = new(PipeKind.Item, PipeConfig.TransferSeconds);

    /// <summary>Each pipe's side roles and ports: which arms into a container take items out of it and which deliver into
    /// it, and through which of a station's ports.</summary>
    public SideRoles Ports { get; } = new(SideRoles.PipeDefault);

    /// <summary>One authoritative frame: every <see cref="PipeConfig.TransferSeconds"/>, finds the item pipes of the loaded
    /// chunks, forgets the side roles of pipes that are gone and runs one transfer along each network.</summary>
    public void Update(float deltaTime, ChunkManager chunks, ChestManager chests, MachineManager machines, DropManager drops)
    {
        var world = new Containers(chunks, chests, machines, stations);
        _sweep.Run(deltaTime, chunks, Ports, ends => Transfer(ends, world, drops));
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
        return Hand(ends.Where(e => e.Target != from && Ports.Pushes(e.Pipe, e.Face)).ToList(), id, count,
            new Containers(chunks, chests, machines, stations));
    }

    /// <summary>
    /// A station that throws its product out as it finishes (<see cref="StationOutput"/>) hands <paramref name="count"/> of
    /// <paramref name="id"/> to the item pipes against any of its cells (<paramref name="cell"/> is one of them): first the
    /// sides that pull from it on auto or its <see cref="StationPort.Product"/>, then every other linked side that is not
    /// disabled, each to the delivering ends of its network that are not the station itself, as many as they take. Returns
    /// how many went. A tool or a gear piece is new here, so it goes like anything else (<see cref="ChestTransfer.Place"/>).
    /// </summary>
    public int DeliverFromStation((int X, int Y, int Z) cell, ushort id, int count, ChunkManager chunks,
        ChestManager chests, MachineManager machines)
    {
        var world = new Containers(chunks, chests, machines, stations);
        var left = count;
        foreach (var takers in TakersRound(cell, chunks))
        {
            if (left <= 0) break;
            left -= Hand(takers, id, left, world);
        }
        return count - left;
    }

    /// <summary>
    /// Whether the pipes a station at <paramref name="cell"/> hands its product to (<see cref="DeliverFromStation"/>) reach
    /// a quern, a spinning wheel or a loom that works <paramref name="id"/>: one that took none of it is only full, and
    /// takes more once its unit is done.
    /// </summary>
    public bool LeadsToFullStation((int X, int Y, int Z) cell, ushort id, ChunkManager chunks) =>
        TakersRound(cell, chunks).Any(takers => takers.Exists(end => HandStationWorks(end, id, chunks)));

    private bool HandStationWorks(PipeEnd end, ushort id, ChunkManager chunks)
    {
        var block = chunks.GetBlockGlobal(end.Target.X, end.Target.Y, end.Target.Z);
        if (BlockType.ById[block]?.HandStation is not { } kind || ContentRegistry.HandStationRecipe(kind, id) == null) return false;
        var port = Ports.PortOf(end.Pipe, end.Face);
        var ports = StationPortCatalog.PortsOf(block);
        return port == SideRoles.AutoPort || (port < ports.Count && !StationPortCatalog.IsOutput(ports[port]));
    }

    // The delivering ends of every pipe against the station, a list a pipe: first the pipes that pull its product, then
    // the rest; never an end at the station itself
    private IEnumerable<List<PipeEnd>> TakersRound((int X, int Y, int Z) cell, ChunkManager chunks)
    {
        var station = StationCells(chunks, cell);
        var exits = new List<(int X, int Y, int Z)>();
        var others = new List<(int X, int Y, int Z)>();
        foreach (var at in station)
            for (var face = 0; face < SideRoles.Faces.Length; face++)
            {
                var (dx, dy, dz) = SideRoles.Faces[face];
                var pipe = (at.X + dx, at.Y + dy, at.Z + dz);
                var side = SideRoles.Opposite(face);
                if (station.Contains(pipe) || PipeShape.KindOf(chunks.GetBlockGlobal(pipe.Item1, pipe.Item2, pipe.Item3)) != PipeKind.Item
                    || (PipeShape.ConnectionMaskAt(chunks, pipe.Item1, pipe.Item2, pipe.Item3) & 1 << side) == 0
                    || Ports.RoleOf(pipe, side) == SideRole.Disabled)
                    continue;
                (TakesProduct(pipe, side, chunks, at) ? exits : others).Add(pipe);
            }
        return exits.Concat(others).Distinct().Select(pipe =>
            PipeNetworks.EndsOf(pipe, chunks, new HashSet<(int X, int Y, int Z)>())
                .Where(e => !station.Contains(e.Target) && Ports.Pushes(e.Pipe, e.Face)).ToList());
    }

    // Whether the pipe's side against the station cell pulls its product: a pulling side on auto or on its product port
    private bool TakesProduct((int X, int Y, int Z) pipe, int side, ChunkManager chunks, (int X, int Y, int Z) at)
    {
        if (!Ports.Pulls(pipe, side)) return false;
        var port = Ports.PortOf(pipe, side);
        var ports = StationPorts.PortsAt(chunks, at, out _);
        return port == SideRoles.AutoPort || port < ports.Count && ports[port] == StationPort.Product;
    }

    // Every cell of the station the cell belongs to: a multiblock's whole volume, else the cell alone
    private static HashSet<(int X, int Y, int Z)> StationCells(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        if (!Multiblock.TryResolveAnchor(chunks, cell.X, cell.Y, cell.Z, out var anchor, out var facing, out var type)
            || type?.Multiblock is not { } pattern)
            return [cell];
        var cells = new HashSet<(int X, int Y, int Z)>();
        foreach (var part in pattern.CellsAt(facing))
            cells.Add(((int)anchor.X + part.X, (int)anchor.Y + part.Y, (int)anchor.Z + part.Z));
        return cells;
    }

    // What a transfer reaches: the chests, machines and stations of the world
    private readonly record struct Containers(ChunkManager Chunks, ChestManager Chests, MachineManager Machines,
        StationPorts? Stations);

    // Every pulling end of the network gives one stack's worth of something a delivering end takes
    private void Transfer(List<PipeEnd> ends, Containers world, DropManager drops)
    {
        var givers = ends.Where(e => Ports.Pulls(e.Pipe, e.Face)).ToList();
        if (givers.Count == 0) return;
        var takers = ends.Where(e => Ports.Pushes(e.Pipe, e.Face)).ToList();
        foreach (var giver in givers)
        {
            var others = takers.Where(t => t.Target != giver.Target).ToList();
            if (others.Count == 0) continue;
            if (world.Chests.Open(world.Chunks, giver.Target.X, giver.Target.Y, giver.Target.Z) is { } source)
            {
                GiveFromChest(source, others, world);
                continue;
            }
            GiveFromStation(giver, others, world, drops);
        }
    }

    private void GiveFromChest(ChestState source, List<PipeEnd> takers, Containers world)
    {
        for (var slot = 0; slot < source.SlotCount; slot++)
        {
            var stack = source[slot];
            if (stack.IsEmpty || stack.Instance != null) continue;
            var moved = Hand(takers, stack.Id, Math.Min(stack.Count, PipeConfig.ItemsPerTransfer), world);
            if (moved <= 0) continue;
            source.Set(slot, stack with { Count = stack.Count - moved });
            return;
        }
    }

    // Everything waiting at the station's out-port (the side's, or on auto each in turn) goes to the takers; what none
    // takes stays at a port that keeps things for its pipe (an orb table's), else falls out on top of the station
    private void GiveFromStation(PipeEnd giver, List<PipeEnd> takers, Containers world, DropManager drops)
    {
        if (world.Stations == null) return;
        var ports = StationPorts.PortsAt(world.Chunks, giver.Target, out var anchor);
        var chosen = Ports.PortOf(giver.Pipe, giver.Face);
        for (var i = 0; i < ports.Count; i++)
        {
            if ((chosen != SideRoles.AutoPort && chosen != i) || !StationPortCatalog.IsOutput(ports[i])) continue;
            _pulled.Clear();
            if (!world.Stations.Extract(anchor, ports[i], _pulled)) continue;
            var top = new Vector3(giver.Target.X, giver.Target.Y + 1, giver.Target.Z);
            foreach (var group in _pulled.GroupBy(id => id))
            {
                var left = group.Count() - Hand(takers, group.Key, group.Count(), world);
                left -= world.Stations.PutBack(anchor, ports[i], group.Key, left);
                drops.Spawn(group.Key, top, left);
            }
            return;
        }
    }

    // Hands up to count of id to the takers, starting at a different one each transfer so they share
    private int Hand(List<PipeEnd> takers, ushort id, int count, Containers world)
    {
        var left = count;
        for (var i = 0; i < takers.Count && left > 0; i++)
            left -= Take(takers[(i + _sweep.Turn) % takers.Count], id, left, world);
        return count - left;
    }

    // What the container at the end's target takes of count units of id: a chest what fits, a stamp mill or a sawmill what
    // it has a recipe for and room, a station what its in-port (the side's, or the first that takes it) takes
    private int Take(PipeEnd end, ushort id, int count, Containers world)
    {
        var cell = MachineManager.AnchorOf(world.Chunks, end.Target);
        if (world.Chests.Open(world.Chunks, cell.X, cell.Y, cell.Z) is { } chest) return ChestTransfer.Place(chest, id, count);
        var kind = MachineManager.KindAt(world.Chunks, cell);
        if (MachineKinds.HoldsInput(kind)) return world.Machines.TryInsert(cell, kind, id, count);
        if (world.Stations == null) return 0;
        var ports = StationPorts.PortsAt(world.Chunks, cell, out var anchor);
        var chosen = Ports.PortOf(end.Pipe, end.Face);
        for (var i = 0; i < ports.Count; i++)
        {
            if ((chosen != SideRoles.AutoPort && chosen != i) || StationPortCatalog.IsOutput(ports[i])) continue;
            var taken = world.Stations.Insert(anchor, ports[i], id, count);
            if (taken > 0) return taken;
        }
        return 0;
    }
}
