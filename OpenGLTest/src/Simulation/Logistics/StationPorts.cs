using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Smithing;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// Works the ports of the stations (plans/TODO.md P-20) for the item pipes, GL-free and authoritative: a station's ports
/// are its block's (<see cref="StationPortCatalog"/>, a multiblock's resolved to its anchor), <see cref="Insert"/> puts
/// items in through an in-port one unit at a time by the station's own rules (a kiln's hearth takes only its fuel, its
/// vessel only what melts into it), and <see cref="Extract"/> takes everything waiting at an out-port. A station nobody
/// used yet is tracked first (<paramref name="track"/>, the world's <c>BlockInteractions.TrackStationAt</c>). Main thread
/// only.
/// </summary>
public sealed class StationPorts(
    KilnManager kilns,
    SmithingStations smithing,
    CampfireManager campfires,
    QuernManager querns,
    CastingManager casting,
    Action<(int X, int Y, int Z)>? track = null,
    ArcanaWorks? works = null)
{
    /// <summary>The ports of the station the cell belongs to, and the cell its state is kept under (a multiblock's
    /// anchor); empty for none.</summary>
    public static IReadOnlyList<StationPort> PortsAt(ChunkManager chunks, (int X, int Y, int Z) cell, out Vector3 anchor)
    {
        anchor = new Vector3(cell.X, cell.Y, cell.Z);
        var ports = StationPortCatalog.PortsOf(chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z));
        if (ports.Count > 0 && Multiblock.TryResolveAnchor(chunks, cell.X, cell.Y, cell.Z, out var resolved, out _, out _))
            anchor = resolved;
        // An alembic's glass works its cauldron below
        else if (ports.Count > 0 && AlembicManager.LowerCellOf(chunks, cell) is { } lower)
            anchor = new Vector3(lower.X, lower.Y, lower.Z);
        return ports;
    }

    /// <summary>Puts up to <paramref name="count"/> of <paramref name="id"/> into port <paramref name="port"/> of the station
    /// at <paramref name="anchor"/>; returns how many it took (0 at an out-port or for anything it refuses).</summary>
    public int Insert(Vector3 anchor, StationPort port, ushort id, int count)
    {
        track?.Invoke(((int)anchor.X, (int)anchor.Y, (int)anchor.Z));
        var taken = 0;
        while (taken < count && InsertOne(anchor, port, id)) taken++;
        return taken;
    }

    /// <summary>Takes everything waiting at out-port <paramref name="port"/> of the station at <paramref name="anchor"/>
    /// into <paramref name="output"/>; false when nothing waits (or it is an in-port).</summary>
    public bool Extract(Vector3 anchor, StationPort port, List<ushort> output)
    {
        var (x, y, z) = ((int)anchor.X, (int)anchor.Y, (int)anchor.Z);
        track?.Invoke((x, y, z));
        var before = output.Count;
        switch (port)
        {
            case StationPort.Baked:
                kilns.TryCollectBake(anchor, output);
                break;
            case StationPort.Heated:
                if (!kilns.TryCollectBake(anchor, output)) smithing.Bloomeries.TryCollectHeated(anchor, output);
                break;
            case StationPort.Steel:
                kilns.TryCollectCarburized(anchor, output);
                break;
            case StationPort.Bloom:
                smithing.Bloomeries.TryCollect(anchor, output);
                break;
            case StationPort.Charred:
                smithing.CokeOvens.TryCollect(anchor, output);
                break;
            case StationPort.Cooked:
                output.AddRange(campfires.CollectFinished(x, y, z));
                break;
            case StationPort.Cast:
                output.AddRange(casting.Collect(anchor));
                break;
            case StationPort.Filled:
                works?.OrbTables.TakeFilled((x, y, z), output);
                break;
            case StationPort.Tanned:
                // Only a tanned batch: an empty hand on a vat that holds none would take an unstarted batch back out
                if (smithing.Vats.StateAt(x, y, z) is { Leather: > 0 }
                    && smithing.Vats.TryUse(anchor, 0, 0, out var use))
                    for (var i = 0; i < use.GiveCount; i++) output.Add(use.GiveId);
                break;
        }
        return output.Count > before;
    }

    /// <summary>Puts back what an <see cref="Extract"/> took and no end of the pipe did, at an out-port that holds things for
    /// its pipe (an orb table's); returns how many went back. What any other port gave has left it for good.</summary>
    public int PutBack(Vector3 anchor, StationPort port, ushort id, int count) => port == StationPort.Filled
        ? works?.OrbTables.PutBackFilled(((int)anchor.X, (int)anchor.Y, (int)anchor.Z), id, count) ?? 0
        : 0;

    private bool InsertOne(Vector3 anchor, StationPort port, ushort id)
    {
        var (x, y, z) = ((int)anchor.X, (int)anchor.Y, (int)anchor.Z);
        switch (port)
        {
            // Never a bucket of liquid: nobody is there to take the empty one back
            case StationPort.Fuel when ItemRegistry.TryGet(id) is { LiquidId: 0 } fuel:
                if (kilns.StateAt(x, y, z) != null) return kilns.TryAddFuel(anchor, fuel);
                return smithing.CokeOvens.StateAt(anchor) != null
                    ? smithing.CokeOvens.TryAddFuel(anchor, fuel)
                    : smithing.Bloomeries.TryAddFuel(anchor, fuel);
            case StationPort.Char:
                return smithing.CokeOvens.TryLoad(anchor, id);
            case StationPort.Melt:
                return kilns.TryInsertMelt(anchor, id);
            case StationPort.Bake:
                return kilns.TryLoadBake(anchor, id);
            case StationPort.Heat:
                return kilns.TryLoadBake(anchor, id) || smithing.Bloomeries.TryAddMetal(anchor, id);
            case StationPort.Carburize:
                return kilns.TryLoadCarburize(anchor, id);
            case StationPort.Ore:
                return smithing.Bloomeries.TryAddOre(anchor, id);
            case StationPort.Food:
                return campfires.TryPlaceFood(x, y, z, id);
            case StationPort.Grind or StationPort.Fiber:
                return querns.TryInsert(x, y, z, id);
            case StationPort.Hides or StationPort.Tannin:
            {
                // Only the one item the port names: anything else would collect or take the batch back out
                if (smithing.Vats.StateAt(x, y, z)?.Profile is not { } profile) return false;
                var wanted = port == StationPort.Hides ? profile.BathFor(id) != null : id == profile.TanninId;
                return wanted && smithing.Vats.TryUse(anchor, id, 0, out _);
            }
            case StationPort.Stack:
                return smithing.WorkStations.TryStack(anchor, id);
            case StationPort.Smelt:
                return works?.Alembics.StateAt((x, y, z)) is { } alembic && works.Alembics.TryInsert((x, y, z), alembic.BlockId, id, 1) == 1;
            case StationPort.Orbs:
                return works?.OrbTables.StateAt((x, y, z)) is { } table && works.OrbTables.TryLoad((x, y, z), table.BlockId, id, 1) == 1;
            case StationPort.Extra:
                return smithing.WorkStations.TryStack(anchor, id, asExtra: true);
            default:
                return false;
        }
    }
}
