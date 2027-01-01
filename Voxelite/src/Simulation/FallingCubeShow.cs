using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Simulation;

/// <summary>
/// Which falling cubes are drawn, so a collapse can leave its chunk meshes to the mesh workers without a block showing
/// twice or not at all: a cube that came loose is drawn once its chunk's mesh no longer holds its block, and one that
/// landed stays drawn in its cell until the mesh does (<see cref="Chunk.ShownEdits"/>). Neither waits longer than
/// <see cref="SimulationConfig.FallingCubeMeshWaitSeconds"/>, for a chunk that cannot mesh. Drawing only: the cells,
/// the physics and the wire are at the new state at once. Owned by <see cref="FallingBlockManager"/>; main thread only.
/// </summary>
internal sealed class FallingCubeShow
{
    private struct Wait(FallingBlock cube, Chunk chunk)
    {
        public readonly FallingBlock Cube = cube;
        public float Left = SimulationConfig.FallingCubeMeshWaitSeconds;
        private readonly Chunk _chunk = chunk;
        private readonly int _edit = chunk.Edits;

        // Signed distance, so a count that wrapped still compares
        public readonly bool IsOver => _chunk.ShownEdits - _edit >= 0 || Left <= 0f;
    }

    private readonly List<Wait> _leaving = [];
    private readonly List<Wait> _landed = [];
    private readonly HashSet<FallingBlock> _hidden = [];
    private readonly List<FallingBlock> _drawn = [];

    /// <summary>The cubes to draw, as of the last <see cref="Refresh"/>.</summary>
    internal IReadOnlyList<FallingBlock> Drawn => _drawn;

    /// <summary>The cube's block was just taken out of <paramref name="chunk"/>.</summary>
    internal void Leave(FallingBlock cube, Chunk chunk)
    {
        _leaving.Add(new Wait(cube, chunk));
        _hidden.Add(cube);
    }

    /// <summary>The cube was just written into the cell (<paramref name="cell"/>, its min corner) of
    /// <paramref name="chunk"/>; it is out of the live cubes from now on.</summary>
    internal void Land(FallingBlock cube, Chunk chunk, Vector3 cell)
    {
        cube.RestIn(cell);
        _hidden.Remove(cube);
        _landed.Add(new Wait(cube, chunk));
    }

    /// <summary>Lets go of the cubes whose chunk has caught up and lists what to draw: the <paramref name="live"/> cubes
    /// but for the ones still in a mesh, then the landed ones not in it yet. Once a frame, after the finished meshes
    /// were applied.</summary>
    internal void Refresh(float deltaTime, IReadOnlyList<FallingBlock> live)
    {
        Advance(_leaving, deltaTime, _hidden);
        Advance(_landed, deltaTime, null);

        _drawn.Clear();
        for (var i = 0; i < live.Count; i++)
            if (_hidden.Count == 0 || !_hidden.Contains(live[i])) _drawn.Add(live[i]);
        foreach (var wait in _landed) _drawn.Add(wait.Cube);
    }

    private static void Advance(List<Wait> waits, float deltaTime, HashSet<FallingBlock>? hidden)
    {
        var kept = 0;
        for (var i = 0; i < waits.Count; i++)
        {
            var wait = waits[i];
            wait.Left -= deltaTime;
            if (wait.IsOver) hidden?.Remove(wait.Cube);
            else waits[kept++] = wait;
        }
        waits.RemoveRange(kept, waits.Count - kept);
    }
}
