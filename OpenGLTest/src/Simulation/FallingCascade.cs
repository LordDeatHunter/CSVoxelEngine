using System;
using System.Collections.Generic;
using System.Diagnostics;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Fluids;

namespace VoxelEngine.Simulation;

/// <summary>
/// The falling blocks that lost a neighbor and have yet to notice: an edit, or a cube coming loose, wakes the
/// <c>falls</c> blocks beside and under its cell (<see cref="WakeAround"/>), and every
/// <see cref="SimulationConfig.FallCascadeSeconds"/> the woken ones that hang free topple and wake their own neighbors, so
/// a hanging sheet of gravel comes down ring by ring from where it was touched. Owned by
/// <see cref="FallingBlockManager"/>; main thread only.
/// </summary>
internal sealed class FallingCascade(FallingBlockManager falling)
{
    private readonly Queue<(int X, int Y, int Z)> _woken = new();
    private readonly HashSet<(int X, int Y, int Z)> _waiting = [];
    private float _clock;

    // Woken cells of the ring under way still to look at: more than 0 between two frames only when the budget ran out
    private int _ringLeft;

    /// <summary>How long one frame may spend toppling; at least one woken cell is always taken. Tests lower it.</summary>
    internal TimeSpan FrameBudget { get; set; } = TimeSpan.FromMilliseconds(SimulationConfig.FallCascadeBudgetMs);

    /// <summary>Wakes the falling blocks on the four sides of the cell (x, y, z) and right under it.</summary>
    internal void WakeAround(ChunkManager chunks, int x, int y, int z)
    {
        Wake(chunks, x - 1, y, z);
        Wake(chunks, x + 1, y, z);
        Wake(chunks, x, y, z - 1);
        Wake(chunks, x, y, z + 1);
        Wake(chunks, x, y - 1, z);
    }

    /// <summary>Topples one ring of woken blocks when its time has come. A ring waits while
    /// <see cref="SimulationConfig.FallCascadeMaxCubes"/> cubes are in the air, so a whole ceiling falls in waves, and one
    /// that costs more than <see cref="FrameBudget"/> goes on the next frame.</summary>
    internal void Update(float deltaTime, ChunkManager chunks, FluidManager fluids)
    {
        if (_woken.Count == 0)
        {
            _clock = 0f;
            return;
        }
        _clock += deltaTime;
        if (_ringLeft == 0)
        {
            if (_clock < SimulationConfig.FallCascadeSeconds) return;
            _clock = 0f;
            _ringLeft = _woken.Count;
        }

        var started = Stopwatch.GetTimestamp();
        while (_ringLeft > 0)
        {
            if (falling.Falling.Count >= SimulationConfig.FallCascadeMaxCubes)
            {
                _ringLeft = 0;
                return;
            }
            _ringLeft--;
            var cell = _woken.Dequeue();
            _waiting.Remove(cell);
            falling.TryTopple(chunks, fluids, cell.X, BottomOf(chunks, cell), cell.Z);
            if (Stopwatch.GetElapsedTime(started) >= FrameBudget) return;
        }
    }

    private void Wake(ChunkManager chunks, int x, int y, int z)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || !BlockType.IsFalling(id)) return;
        if (_waiting.Add((x, y, z))) _woken.Enqueue((x, y, z));
    }

    // The foot of the column of falling blocks a cell is part of: the column hangs or stands by it alone
    private static int BottomOf(ChunkManager chunks, (int X, int Y, int Z) cell)
    {
        var y = cell.Y;
        while (chunks.TryGetCell(cell.X, y - 1, cell.Z, out var below, out _) && BlockType.IsFalling(below)) y--;
        return y;
    }
}
