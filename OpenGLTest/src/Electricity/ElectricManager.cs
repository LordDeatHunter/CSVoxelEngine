using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Electricity;

/// <summary>
/// The electric networks of the loaded world. The authoritative side (singleplayer, the server) rescans the loaded chunks
/// for electric blocks every <see cref="ElectricConfig.SweepSeconds"/> and whenever a wire changed, joins them by the
/// wires and by the connectors that stand on them (<see cref="ElectricNetworks"/>), and balances each network every
/// <see cref="ElectricConfig.SolveSeconds"/>: dynamos give what their shaft networks turn them for, motors, furnaces and
/// lamps ask, batteries take the surplus and give it back. Lamps and battery gauges follow at the sweep's pace, in a few
/// levels. Only what is loaded counts, so the loaded part of a network runs on its own. A client runs none of this: it
/// takes each network's reading and the batteries' charges off the station snapshot (<see cref="WriteNet"/>/
/// <see cref="ReadNet"/>). Main thread only.
/// </summary>
public sealed class ElectricManager(WireGraph graph, PowerManager power, KilnManager kilns, BatteryCharges batteries)
{
    private static BlockIdMask? _electricIds;

    private readonly Dictionary<(int X, int Y, int Z), ElectricNode> _nodes = [];
    private readonly Dictionary<(int X, int Y, int Z), ElectricNetwork> _networkOf = [];
    private readonly Dictionary<(int X, int Y, int Z), ElectricReading> _mirrored = [];
    private readonly ChunkCellCache _cells = new();
    private List<ElectricNetwork> _networks = [];
    private float _sweepIn;
    private float _sinceSolve;
    private int _builtVersion = -1;

    /// <summary>The networks as they were last built (none on a client).</summary>
    public IReadOnlyList<ElectricNetwork> Networks => _networks;

    private static BlockIdMask ElectricIds => _electricIds ??=
        new BlockIdMask(BlockType.Types.Values.Where(t => t.Electric != null).Select(t => t.Id));

    /// <summary>The share of its draw the consumer at <paramref name="cell"/> gets, 0..1; 0 off every network.</summary>
    public float ShareAt((int X, int Y, int Z) cell) => _networkOf.TryGetValue(cell, out var network) ? network.Satisfaction : 0f;

    /// <summary>What the network of the block at <paramref name="cell"/> gives, asks and carries, or null when it is in
    /// none. The server's on a client.</summary>
    public ElectricReading? ReadingAt((int X, int Y, int Z) cell) =>
        _networkOf.TryGetValue(cell, out var network) ? ElectricReading.Of(network)
        : _mirrored.TryGetValue(cell, out var reading) ? reading : null;

    /// <summary>Whether <paramref name="span"/> shocks what comes near it: bare, and its network has a source with
    /// power.</summary>
    public bool IsLive(WireSpan span) =>
        ItemRegistry.TryGet(span.ItemId)?.Wire is { Insulated: false }
        && (ReadingAt(span.A) ?? ReadingAt(span.B)) is { Live: true };

    /// <summary>One frame of the authoritative side.</summary>
    public void Update(float deltaTime, ChunkManager chunks)
    {
        if (deltaTime <= 0f) return;
        _sweepIn -= deltaTime;
        _sinceSolve += deltaTime;
        if (_sweepIn <= 0f || _builtVersion != graph.Version)
        {
            if (_sweepIn <= 0f)
            {
                _sweepIn = ElectricConfig.SweepSeconds;
                ShowLevels(chunks);
            }
            Rebuild(chunks);
        }
        if (_sinceSolve < ElectricConfig.SolveSeconds) return;
        foreach (var network in _networks) Balance(network, _sinceSolve);
        _sinceSolve = 0f;
    }

    // Finds every electric block and joins them anew; each network starts from a balance over no time worth speaking of, so
    // nothing reads as dark between a rebuild and the next balance
    private void Rebuild(ChunkManager chunks)
    {
        _builtVersion = graph.Version;
        _nodes.Clear();
        foreach (var (cell, id) in PaletteSweep.CellsHolding(chunks, ElectricIds))
            if (chunks.TryGetCell(cell.X, cell.Y, cell.Z, out _, out var state))
                _nodes[cell] = new ElectricNode(cell, id, state, BlockType.ById[id]!.Electric!);

        var joins = new List<ElectricNetworks.Join>();
        foreach (var span in graph.Spans.Values)
            if (ItemRegistry.TryGet(span.ItemId)?.Wire is { } wire)
                joins.Add(new ElectricNetworks.Join(span.A, span.B, wire.Flow));
        foreach (var node in _nodes.Values)
            if (node.Profile.Kind == ElectricKind.Connector && BlockType.ById[node.BlockId] is { FacesAny: true })
                joins.Add(new ElectricNetworks.Join(node.Cell, HolderOf(chunks, node), float.PositiveInfinity));

        _networks = ElectricNetworks.Build(_nodes, joins);
        _networkOf.Clear();
        foreach (var network in _networks)
        {
            foreach (var node in network.Nodes) _networkOf[node.Cell] = network;
            Balance(network, _sinceSolve > 0f ? _sinceSolve : 1e-3f);
        }
        _sinceSolve = 0f;
    }

    // The block a connector stands on; any cell of a multiblock stands for its anchor
    private static (int X, int Y, int Z) HolderOf(ChunkManager chunks, ElectricNode connector)
    {
        var normal = FaceMount.NormalOf(connector.State);
        return BlockAt(chunks, (connector.Cell.X - (int)normal.X, connector.Cell.Y - (int)normal.Y, connector.Cell.Z - (int)normal.Z));
    }

    /// <summary>The cell that stands for the electric block at <paramref name="cell"/>: its anchor for a cell of a
    /// multiblock, else itself.</summary>
    public static (int X, int Y, int Z) BlockAt(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        Multiblock.IsMultiblockCell(chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z))
        && Multiblock.TryResolveAnchor(chunks, cell.X, cell.Y, cell.Z, out var anchor, out _, out _)
            ? anchor.BlockCell()
            : cell;

    private void Balance(ElectricNetwork network, float seconds)
    {
        foreach (var node in network.Nodes)
        {
            node.Supply = node.Profile.Kind == ElectricKind.Dynamo ? SupplyOf(node) : 0f;
            node.Demand = DemandOf(node);
            if (node.Profile.Kind == ElectricKind.Battery) node.Charge = batteries.At(node.Cell);
        }
        network.Balance(seconds);
        foreach (var node in network.Nodes)
            if (node.Profile.Kind == ElectricKind.Battery)
                batteries.Set(node.Cell, node.Charge);
    }

    // By its speed, and by the share of its load the sources of its shafts really turn (PowerNetwork.DriveShare)
    private float SupplyOf(ElectricNode dynamo) => power.NetworkAt(dynamo.Cell) is { } shafts
        ? dynamo.Profile.Supply * shafts.SpeedOf(dynamo.Cell) * shafts.DriveShare
        : 0f;

    private float DemandOf(ElectricNode node) => node.Profile.Kind switch
    {
        ElectricKind.Lamp => node.Profile.Draw,
        // A motor asks by the load on its shafts, and a little to turn over
        ElectricKind.Motor => node.Profile.Draw * MathUtils.Lerp(ElectricConfig.MotorIdleShare, 1f,
            power.NetworkAt(node.Cell)?.LoadShare ?? 0f),
        ElectricKind.Furnace => kilns.StateAt(node.Cell.X, node.Cell.Y, node.Cell.Z) is { } kiln && KilnManager.HasWork(kiln)
            ? node.Profile.Draw
            : 0f,
        _ => 0f,
    };

    // Lamps take the block of their level and batteries the stage of their charge. Every level of a lamp stands, falls and
    // washes away alike, so of the edit hooks only the write's own apply: it is saved, sent and relit
    private void ShowLevels(ChunkManager chunks)
    {
        _cells.BeginFrame(chunks);
        foreach (var node in _nodes.Values)
        {
            var (x, y, z) = node.Cell;
            if (node.Profile.Kind is not (ElectricKind.Lamp or ElectricKind.Battery)
                || !_cells.TryGetCell(x, y, z, out var id, out var state) || BlockType.ById[id] is not { } type)
                continue;
            if (type.LampLevels.Length > 0)
            {
                var level = LevelGauge.Next(Array.IndexOf(type.LampLevels, id), ShareAt(node.Cell), ElectricConfig.LampShares);
                var shown = type.LampLevels[Math.Min(level, type.LampLevels.Length - 1)];
                if (shown != id) _cells.Write(x, y, z, shown, state, remesh: true);
            }
            else if (type is { StageCount: > 1, Electric.Kind: ElectricKind.Battery })
            {
                var stage = LevelGauge.Next(state, batteries.At(node.Cell) / type.Electric.Capacity, GaugeEdges(type.StageCount));
                if (stage != state) _cells.Write(x, y, z, id, (byte)stage, remesh: true);
            }
        }
        _cells.FlushDirty(chunks);
    }

    // Halfway between two stages
    private static float[] GaugeEdges(int stages) =>
        [.. Enumerable.Range(0, stages - 1).Select(i => (i + 0.5f) / (stages - 1))];

    /// <summary>Forgets the charge of every battery that is gone from a loaded cell without having been dropped (a creative
    /// player's), so a later one there starts empty.</summary>
    public void ForgetGone(ChunkManager chunks)
    {
        var gone = batteries.All.Keys.Where(c => chunks.TryGetCell(c.X, c.Y, c.Z, out var id, out _)
                                                 && BatteryCharges.ProfileOf(id) == null).ToList();
        foreach (var cell in gone) batteries.Set(cell, 0f);
    }

    /// <summary>Writes each network's reading with its cells, then the batteries' charges.</summary>
    public void WriteNet(PacketWriter writer)
    {
        // A block alone on no wire reads as nothing, which its absence says too
        var sent = _networks.Where(n => n.Nodes.Count > 1).Take(StationNetCodec.MaxEntries).ToList();
        writer.Write(sent.Count);
        foreach (var network in sent)
        {
            var reading = ElectricReading.Of(network);
            writer.Write(reading.Supply);
            writer.Write(reading.Demand);
            writer.Write(reading.Flowing);
            writer.Write(reading.Satisfaction);
            writer.Write(reading.Live);
            var cells = Math.Min(network.Nodes.Count, StationNetCodec.MaxEntries);
            writer.Write(cells);
            for (var i = 0; i < cells; i++)
                StationNetCodec.WriteCell(writer, network.Nodes[i].Cell.X, network.Nodes[i].Cell.Y, network.Nodes[i].Cell.Z);
        }
        var charged = _nodes.Values.Where(n => batteries.At(n.Cell) > 0f).Take(StationNetCodec.MaxEntries).ToList();
        writer.Write(charged.Count);
        foreach (var node in charged)
        {
            StationNetCodec.WriteCell(writer, node.Cell.X, node.Cell.Y, node.Cell.Z);
            writer.Write(batteries.At(node.Cell));
        }
    }

    /// <summary>Takes the server's readings and charges (a client).</summary>
    public void ReadNet(PacketReader reader)
    {
        _mirrored.Clear();
        var networks = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < networks; i++)
        {
            var reading = new ElectricReading(ReadAmount(reader), ReadAmount(reader), ReadAmount(reader), ReadAmount(reader),
                reader.ReadBool());
            var cells = StationNetCodec.ReadCount(reader);
            for (var c = 0; c < cells; c++) _mirrored[StationNetCodec.ReadCell(reader)] = reading;
        }
        batteries.Clear();
        var charged = StationNetCodec.ReadCount(reader);
        for (var i = 0; i < charged; i++) batteries.Set(StationNetCodec.ReadCell(reader), ReadAmount(reader));
    }

    private static float ReadAmount(PacketReader reader)
    {
        var amount = StationNetCodec.ReadFinite(reader);
        return amount >= 0f ? amount : throw new InvalidDataException("electric amount below 0");
    }
}
