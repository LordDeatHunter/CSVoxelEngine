using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.Simulation.Logistics;

/// <summary>
/// The transfer clock and network walk every pipe kind shares (plans/TODO.md P-20): every <paramref name="seconds"/> it
/// finds the loaded pipes of <paramref name="kind"/>, forgets the side roles of pipes that are gone from loaded chunks and
/// hands each network's ends (<see cref="PipeNetworks.EndsOf"/>) to the kind's own transfer, bumping <see cref="Turn"/>
/// once a sweep so a kind can take its receivers in turn. Main thread only.
/// </summary>
public sealed class PipeSweep(PipeKind kind, float seconds)
{
    private float _clock;

    /// <summary>Counts the sweeps run.</summary>
    public int Turn { get; private set; }

    /// <summary>Runs one sweep when the clock comes round: <paramref name="transfer"/> once per network.</summary>
    public void Run(float deltaTime, ChunkManager chunks, SideRoles ports, Action<List<PipeEnd>> transfer)
    {
        if (deltaTime <= 0f) return;
        _clock -= deltaTime;
        if (_clock > 0f) return;
        _clock = seconds;
        var pipes = PipeNetworks.Pipes(chunks, kind);
        foreach (var cell in ports.Cells.Where(c => chunks.ChunkAt(c.X, c.Y, c.Z) != null && !pipes.Contains(c)).ToList())
            ports.Forget(cell);
        Turn++;
        var seen = new HashSet<(int X, int Y, int Z)>();
        foreach (var pipe in pipes)
        {
            if (seen.Contains(pipe)) continue;
            transfer(PipeNetworks.EndsOf(pipe, chunks, seen));
        }
    }
}
