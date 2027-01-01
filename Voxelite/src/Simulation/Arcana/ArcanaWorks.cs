using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>
/// The arcana works as one world component: the alembics (<see cref="Alembics"/>), the orb tables
/// (<see cref="OrbTables"/>) and the gas pipes between them (<see cref="GasPipes"/>), with the one frame order, save and
/// station-snapshot part they share. Authoritative side ticks (<see cref="Update"/>); a client only reads the snapshot
/// (<see cref="ReadNet"/>). Main thread only.
/// </summary>
public sealed class ArcanaWorks
{
    /// <summary>The alembics.</summary>
    public AlembicManager Alembics { get; } = new();

    /// <summary>The orb tables.</summary>
    public OrbTableManager OrbTables { get; } = new();

    /// <summary>The gas pipes.</summary>
    public GasPipeManager GasPipes { get; } = new();

    /// <summary>The boilers' steam the gas pipes bring the alembics.</summary>
    public SteamPipes Steam { get; }

    public ArcanaWorks() => Steam = new SteamPipes(GasPipes.Ports);

    /// <summary>One authoritative frame: the alembics smelt (<paramref name="steam"/> says how near steam a
    /// cauldron is), the gas pipes carry, the orb tables hand their orbs on, and works whose blocks are gone drop what they
    /// held.</summary>
    public void Update(float deltaTime, ChunkManager chunks, Func<(int X, int Y, int Z), SteamReach> steam,
        IArcanaWorksOutlet outlet)
    {
        Steam.BeginTick();
        Alembics.Update(deltaTime, chunks, steam, outlet);
        GasPipes.Update(deltaTime, chunks, Alembics, OrbTables, outlet);
        OrbTables.Update(deltaTime, chunks, outlet);
    }

    /// <summary>
    /// The gases the pipes can deliver to the orb table at <paramref name="table"/> right now: those lying in the alembics
    /// at the drawing ends of the gas networks that deliver to it.
    /// </summary>
    public HashSet<ArcanaOrb> GasAt(ChunkManager chunks, (int X, int Y, int Z) table)
    {
        var found = new HashSet<ArcanaOrb>();
        var seen = new HashSet<(int X, int Y, int Z)>();
        foreach (var (dx, dy, dz) in SideRoles.Faces)
        {
            var pipe = (table.X + dx, table.Y + dy, table.Z + dz);
            if (seen.Contains(pipe) || PipeShape.KindOf(chunks.GetBlockGlobal(pipe.Item1, pipe.Item2, pipe.Item3)) != PipeKind.Gas)
                continue;
            var ends = PipeNetworks.EndsOf(pipe, chunks, seen);
            if (!ends.Exists(e => e.Target == table && GasPipes.Ports.Pushes(e.Pipe, e.Face))) continue;
            foreach (var end in ends)
                if (GasPipes.Ports.Pulls(end.Pipe, end.Face) && AlembicManager.LowerCellOf(chunks, end.Target) is { } lower
                                                             && Alembics.StateAt(lower) is { } state)
                    foreach (var layer in state.Gas.Layers)
                        found.Add(layer.Gas);
        }
        return found;
    }

    /// <summary>Why the orb table at <paramref name="table"/> cannot start infusing, or <see cref="InfuseBlock.None"/>. The
    /// same on a client, whose mirror holds all it reads.</summary>
    public InfuseBlock BlockOf(ChunkManager chunks, (int X, int Y, int Z) table) => BlockOf(table, GasAt(chunks, table));

    /// <summary><see cref="BlockOf(ChunkManager, ValueTuple{int, int, int})"/> for the gases found at the table already.</summary>
    public InfuseBlock BlockOf((int X, int Y, int Z) table, HashSet<ArcanaOrb> gases)
    {
        if (OrbTables.StateAt(table) is not { Aspect: { } aspect } state) return InfuseBlock.NoAspect;
        if (state.Filled.Count >= ArcanaWorksConfig.TableFilledCap) return InfuseBlock.OutputFull;
        if (state.Filling.Aspect != null && state.Filling.Aspect != aspect) return InfuseBlock.OtherGas;
        if (state.NextTier == 0) return InfuseBlock.NoOrb;
        return gases.Contains(new ArcanaOrb(aspect, state.NextTier)) ? InfuseBlock.None : InfuseBlock.NoGas;
    }

    /// <summary>Starts infusing one orb on the table at <paramref name="table"/>, or stops (<paramref name="on"/> false).
    /// A table already infusing goes on with its one orb, whoever presses; false, starting nothing, when something is in the
    /// way (<see cref="BlockOf(ChunkManager, ValueTuple{int, int, int})"/>).</summary>
    public bool TryInfuse(ChunkManager chunks, (int X, int Y, int Z) table, bool on)
    {
        if (on && OrbTables.StateAt(table) is { Infusing: true }) return true;
        if (on && BlockOf(chunks, table) != InfuseBlock.None) return false;
        OrbTables.SetInfusing(table, on);
        return true;
    }

    /// <summary>The works' part of <c>stations.json</c>, or null when nothing is worth saving.</summary>
    internal ArcanaWorksSaveData? Capture()
    {
        var data = new ArcanaWorksSaveData
        {
            Alembics = Alembics.Capture(),
            OrbTables = OrbTables.Capture(),
            GasPipeRoles = GasPipes.Ports.Capture(),
        };
        return data.Alembics.Count == 0 && data.OrbTables.Count == 0 && data.GasPipeRoles is not { Count: > 0 } ? null : data;
    }

    /// <summary>Restores the works from <c>stations.json</c>; returns how many saved entries or parts were dropped.</summary>
    internal int Restore(ArcanaWorksSaveData? saved) => saved == null ? 0
        : Alembics.Restore(saved.Alembics) + OrbTables.Restore(saved.OrbTables) + GasPipes.Ports.Restore(saved.GasPipeRoles);

    /// <summary>Writes the alembics, the orb tables and the gas pipes' roles, for the station broadcast.</summary>
    internal void WriteNet(PacketWriter writer)
    {
        Alembics.WriteNet(writer);
        OrbTables.WriteNet(writer);
        GasPipes.Ports.WriteNet(writer);
    }

    /// <summary>Replaces the mirrors with a snapshot written by <see cref="WriteNet"/>.</summary>
    internal void ReadNet(PacketReader reader)
    {
        Alembics.ReadNet(reader);
        OrbTables.ReadNet(reader);
        GasPipes.Ports.ReadNet(reader);
    }
}
