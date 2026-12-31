using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Logistics;

namespace VoxelEngine.Simulation.Arcana;

/// <summary>
/// The gas pipes, the <see cref="PipeKind.Gas"/> pipe kind (it never joins an item or fluid pipe): their networks
/// (<see cref="PipeSweep"/>, the walk every pipe kind shares) reach into alembics, either half, and orb tables. Every
/// <see cref="ArcanaWorksConfig.GasTransferSeconds"/> each orb table at a delivering end, in turn, takes up to what it wants
/// (<see cref="OrbTableManager.Wants"/>: its aspect at its orb's tier) from the first alembic at a pulling end whose glass
/// holds that gas. A pipe side nobody set does both (an alembic only gives and a table only takes, so a plain line works),
/// and the wrench sets a side's role like any pipe's. Gas moves at once from glass to orb, unit for unit: none is made or
/// lost in a pipe. The same pipes carry a boiler's steam to an alembic (<see cref="Power.SteamPipes"/>), which is no gas and
/// moves nothing here. Authoritative side only; main thread only.
/// </summary>
public sealed class GasPipeManager
{
    private readonly PipeSweep _sweep = new(PipeKind.Gas, ArcanaWorksConfig.GasTransferSeconds);
    // When each table fed may be heard again, on this manager's own clock
    private readonly Dictionary<(int X, int Y, int Z), double> _quietUntil = new();
    private double _clock;

    /// <summary>Each gas pipe's side roles: which arms draw gas from an alembic and which deliver it to a table.</summary>
    public SideRoles Ports { get; } = new(_ => SideRole.Both);

    /// <summary>One authoritative frame: a transfer along every gas network when the clock comes round, heard at
    /// the table through <paramref name="outlet"/>.</summary>
    public void Update(float deltaTime, ChunkManager chunks, AlembicManager alembics, OrbTableManager tables,
        IArcanaWorksOutlet outlet)
    {
        _clock += deltaTime;
        _sweep.Run(deltaTime, chunks, Ports, ends => Transfer(ends, chunks, alembics, tables, outlet));
    }

    // Gas goes over twice a second; it is heard at a table only now and then
    private void Hiss((int X, int Y, int Z) table, IArcanaWorksOutlet outlet)
    {
        if (_quietUntil.TryGetValue(table, out var until) && _clock < until) return;
        _quietUntil[table] = _clock + AudioConfig.GasHissEverySeconds;
        outlet.Sound(SfxLibrary.GasHissGroup, new Vector3(table.X + 0.5f, table.Y + 0.5f, table.Z + 0.5f));
    }

    private void Transfer(List<PipeEnd> ends, ChunkManager chunks, AlembicManager alembics, OrbTableManager tables,
        IArcanaWorksOutlet outlet)
    {
        var takers = ends.Where(e => Ports.Pushes(e.Pipe, e.Face)
                                     && OrbTableManager.IsTable(chunks.GetBlockGlobal(e.Target.X, e.Target.Y, e.Target.Z)))
            .ToList();
        if (takers.Count == 0) return;
        var givers = new List<AlembicState>();
        foreach (var end in ends)
        {
            if (!Ports.Pulls(end.Pipe, end.Face) || AlembicManager.LowerCellOf(chunks, end.Target) is not { } lower
                || alembics.StateAt(lower) is not { } state || givers.Contains(state))
                continue;
            givers.Add(state);
        }
        if (givers.Count == 0) return;
        for (var i = 0; i < takers.Count; i++)
        {
            var table = takers[(i + _sweep.Turn) % takers.Count].Target;
            if (tables.Wants(table) is not { } wanted) continue;
            var (gas, units) = wanted;
            foreach (var giver in givers)
            {
                var taken = giver.Gas.Take(gas, units);
                if (taken == 0) continue;
                var poured = tables.Pour(table, gas, taken);
                // The table said it wants this much, so all of it goes; anything it did not take goes back on top
                if (poured < taken) giver.Gas.Add(gas, taken - poured);
                if (poured > 0) Hiss(table, outlet);
                break;
            }
        }
    }
}
