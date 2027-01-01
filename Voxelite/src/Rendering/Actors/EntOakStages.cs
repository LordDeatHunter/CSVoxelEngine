using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;
using Silk.NET.OpenGL;
using VoxelEngine.Entities.Ents;

namespace VoxelEngine.Rendering.Actors;

/// <summary>What a sleeping ent's oak goes through as it changes.</summary>
internal enum EntOakChange
{
    /// <summary>Nothing: it stands whole, or is gone.</summary>
    None,

    /// <summary>It grows up from an acorn, a younger oak at every stage.</summary>
    Growing,

    /// <summary>Its crown comes off the waking ent.</summary>
    Shedding,

    /// <summary>Its crown closes round the settling ent: the stages of <see cref="Shedding"/>, the last first.</summary>
    Closing,
}

/// <summary>
/// One <see cref="EntOakChange"/> as a row of whole meshes, each some blocks more or fewer than the one before, so a leaf is
/// there or gone but never of another size than the forest's. Built on a worker in the order they are shown in; a stage that is
/// not in yet is stood in for by the one before it. Render thread only, but for the building.
/// </summary>
internal sealed class EntOakStages : IDisposable
{
    private readonly ConcurrentQueue<(int Stage, EntOakMesh Mesh)> _built = new();
    private readonly EntOakMeshes?[] _stages;
    private volatile bool _dropped;

    /// <param name="change">What it shows.</param>
    /// <param name="last">Its last stage; the first is 0.</param>
    /// <param name="build">The mesh of a stage; called on a worker.</param>
    internal EntOakStages(EntOakChange change, int last, Func<int, EntOakMesh> build)
    {
        Change = change;
        _stages = new EntOakMeshes?[last + 1];
        Task.Run(() =>
        {
            try
            {
                for (var n = 0; n <= last && !_dropped; n++)
                {
                    var stage = Backward ? last - n : n;
                    _built.Enqueue((stage, build(stage)));
                }
            }
            catch (Exception e)
            {
                Log.WriteLine($"[ent] a stage of an ent's oak failed: {e.GetBaseException()}");
            }
        });
    }

    internal EntOakChange Change { get; }

    private bool Backward => Change == EntOakChange.Closing;

    /// <summary>Uploads the stages the worker has finished.</summary>
    internal void Take(GL gl)
    {
        while (_built.TryDequeue(out var built)) _stages[built.Stage] = new EntOakMeshes(gl, built.Mesh);
    }

    /// <summary>The meshes of <paramref name="stage"/>, or of the nearest one shown before it; null while none is in.</summary>
    internal EntOakMeshes? At(int stage)
    {
        for (var s = Math.Clamp(stage, 0, _stages.Length - 1); s >= 0 && s < _stages.Length; s += Backward ? 1 : -1)
            if (_stages[s] is { } meshes) return meshes;
        return null;
    }

    public void Dispose()
    {
        _dropped = true;
        foreach (var stage in _stages) stage?.Dispose();
    }
}
