using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;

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
    /// cauldron is), the gas pipes carry, and works whose blocks are gone drop what they held.</summary>
    public void Update(float deltaTime, ChunkManager chunks, Func<(int X, int Y, int Z), SteamReach> steam,
        Action<ushort, Vector3, int> drop, Action<ItemStack, Vector3> dropInstance)
    {
        Steam.BeginTick();
        Alembics.Update(deltaTime, chunks, steam, drop);
        GasPipes.Update(deltaTime, chunks, Alembics, OrbTables);
        OrbTables.Update(chunks, drop, dropInstance);
    }

    /// <summary>
    /// The aspects a click on the orb table at <paramref name="table"/> cycles through: those of the gas lying in the
    /// alembics its gas pipes reach (in catalog order), or every aspect when no gas reaches it.
    /// </summary>
    public IReadOnlyList<ArcanaAspect> OfferedAt(ChunkManager chunks, (int X, int Y, int Z) table)
    {
        var found = new HashSet<ArcanaAspect>();
        var seen = new HashSet<(int X, int Y, int Z)>();
        foreach (var (dx, dy, dz) in SideRoles.Faces)
        {
            var pipe = (table.X + dx, table.Y + dy, table.Z + dz);
            if (seen.Contains(pipe) || PipeShape.KindOf(chunks.GetBlockGlobal(pipe.Item1, pipe.Item2, pipe.Item3)) != PipeKind.Gas)
                continue;
            foreach (var end in PipeNetworks.EndsOf(pipe, chunks, seen))
                if (AlembicManager.LowerCellOf(chunks, end.Target) is { } lower && Alembics.StateAt(lower) is { } state)
                    foreach (var layer in state.Gas.Layers)
                        found.Add(layer.Gas.Aspect);
        }
        var all = ArcanaRegistry.Catalog.All;
        return found.Count == 0 ? all : all.Where(found.Contains).ToList();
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
