using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Simulation.Logistics;

namespace VoxelEngine.Simulation.Power;

/// <summary>
/// Steam through the gas pipes, GL-free and authoritative: which boilers reach an alembic by pipe. A gas pipe side that
/// draws (<see cref="SideRoles.Pulls"/>) takes a boiler's steam and one that delivers brings it to either half of an
/// alembic; steam is not metered and never becomes gas, so it lies in no glass and fills no orb. Each network's walk is
/// kept and only compared with the pipes that stand, once a tick, so a pipe broken, cut or joined counts at once
/// (<see cref="BeginTick"/>). Main thread only.
/// </summary>
public sealed class SteamPipes(SideRoles ports)
{
    // Ticks between two clearings of the kept networks, so one nobody asks about any more is let go
    private const int KeepTicks = 2048;

    private readonly Dictionary<(int X, int Y, int Z), Network> _networks = new();
    private int _tick;

    /// <summary>A new tick: every kept network is compared with the standing pipes again before it is next used.</summary>
    public void BeginTick()
    {
        if (++_tick % KeepTicks == 0) _networks.Clear();
    }

    /// <summary>The nearest to steam the pipes bring the alembic at lower cell <paramref name="lower"/>, through either
    /// half; <paramref name="boiler"/> says how near steam the boiler a cell belongs to is.</summary>
    public SteamReach At(ChunkManager chunks, (int X, int Y, int Z) lower, Func<(int X, int Y, int Z), SteamReach> boiler)
    {
        var best = SteamReach.NoBoiler;
        for (var half = 0; half < 2; half++)
        for (var face = 0; face < SideRoles.Faces.Length; face++)
        {
            var (dx, dy, dz) = SideRoles.Faces[face];
            var pipe = (lower.X + dx, lower.Y + half + dy, lower.Z + dz);
            var toward = SideRoles.Opposite(face);
            if (PipeShape.KindOf(chunks.GetBlockGlobal(pipe.Item1, pipe.Item2, pipe.Item3)) != PipeKind.Gas
                || (PipeShape.ConnectionMaskAt(chunks, pipe.Item1, pipe.Item2, pipe.Item3) & 1 << toward) == 0
                || !ports.Pushes(pipe, toward))
                continue;
            foreach (var end in NetworkAt(chunks, pipe).Boilers)
            {
                if (!ports.Pulls(end.Pipe, end.Face)) continue;
                var reach = boiler(end.Target);
                if (reach > best) best = reach;
                if (best == SteamReach.Steams) return best;
            }
        }
        return best;
    }

    // The network of the pipe at `cell`: the kept one while its pipes stand as they were walked, else walked again
    private Network NetworkAt(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        if (_networks.TryGetValue(cell, out var kept) && kept.Stands(chunks, _tick)) return kept;
        var walked = new Network(chunks, cell, _tick);
        foreach (var pipe in walked.Pipes) _networks[pipe] = walked;
        return walked;
    }

    // One walked network: its pipes, the arms each had and its ends at boilers
    private sealed class Network
    {
        private readonly int[] _arms;
        private int _checkedAt;

        internal Network(ChunkManager chunks, (int X, int Y, int Z) start, int tick)
        {
            var seen = new HashSet<(int X, int Y, int Z)>();
            Boilers = PipeNetworks.EndsOf(start, chunks, seen).FindAll(end =>
                PipeShape.IsBoiler(chunks.GetBlockGlobal(end.Target.X, end.Target.Y, end.Target.Z)));
            Pipes = [.. seen];
            _arms = new int[Pipes.Length];
            for (var i = 0; i < _arms.Length; i++) _arms[i] = ArmsAt(chunks, Pipes[i]);
            _checkedAt = tick;
        }

        internal (int X, int Y, int Z)[] Pipes { get; }

        internal List<PipeEnd> Boilers { get; }

        // Whether every pipe still has the arms it was walked with (a gone pipe has none), looked at once a tick
        internal bool Stands(ChunkManager chunks, int tick)
        {
            if (_checkedAt == tick) return true;
            for (var i = 0; i < Pipes.Length; i++)
                if (ArmsAt(chunks, Pipes[i]) != _arms[i]) return false;
            _checkedAt = tick;
            return true;
        }

        private static int ArmsAt(ChunkManager chunks, (int X, int Y, int Z) cell) =>
            PipeShape.KindOf(chunks.GetBlockGlobal(cell.X, cell.Y, cell.Z)) == PipeKind.Gas
                ? PipeShape.ConnectionMaskAt(chunks, cell.X, cell.Y, cell.Z)
                : -1;
    }
}
