using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The chunks kept on the mesh they show (<see cref="ChunkMeshScheduler.HoldRemesh"/>), by packed key: how many
/// holders each has, whether anything asked for a remesh meanwhile, and the mesh a worker built for it to show when
/// its holder says so (<see cref="ChunkMeshScheduler.RemeshHeld"/>). Main thread only.
/// </summary>
internal sealed class HeldMeshes(MeshBufferPool buffers)
{
    private sealed class Hold
    {
        public int Holders = 1;
        public bool Dirty;
        public ChunkMeshData? Built;
    }

    private readonly Dictionary<long, Hold> _holds = [];

    /// <summary>The held chunks whose requested build has not started yet.</summary>
    internal HashSet<long> Wanted { get; } = [];

    internal bool Contains(long key) => _holds.ContainsKey(key);

    /// <summary>Whether a finished mesh of the held chunk waits to be shown.</summary>
    internal bool IsBuilt(long key) => _holds.TryGetValue(key, out var hold) && hold.Built != null;

    /// <summary>Adds a holder; true for the first one.</summary>
    internal bool Add(long key)
    {
        if (_holds.TryGetValue(key, out var hold))
        {
            hold.Holders++;
            return false;
        }

        _holds[key] = new Hold();
        return true;
    }

    /// <summary>Notes a remesh asked of a held chunk, for its release; false when the chunk is not held.</summary>
    internal bool TryNoteDirty(long key)
    {
        if (!_holds.TryGetValue(key, out var hold)) return false;
        hold.Dirty = true;
        return true;
    }

    /// <summary>Asks for a build of the held chunk's cells as they are now, which covers every remesh noted so far.</summary>
    internal void Want(long key)
    {
        if (!_holds.TryGetValue(key, out var hold)) return;
        hold.Dirty = false;
        Drop(hold);
        Wanted.Add(key);
    }

    /// <summary>Keeps a finished build of a held chunk instead of showing it; false when the chunk is not held.</summary>
    internal bool TryKeep(long key, ChunkMeshData mesh)
    {
        if (!_holds.TryGetValue(key, out var hold)) return false;
        Drop(hold);
        hold.Built = mesh;
        Wanted.Remove(key);
        return true;
    }

    /// <summary>Hands out the kept mesh, which is the caller's from then on.</summary>
    internal bool TryTake(long key, [NotNullWhen(true)] out ChunkMeshData? mesh)
    {
        mesh = null;
        if (!_holds.TryGetValue(key, out var hold)) return false;
        mesh = hold.Built;
        hold.Built = null;
        return mesh != null;
    }

    /// <summary>Drops one holder; true when that let go of a chunk that still has to remesh.</summary>
    internal bool Remove(long key)
    {
        if (!_holds.TryGetValue(key, out var hold) || --hold.Holders > 0) return false;
        // A mesh nobody showed, or a build that never started, leaves the chunk behind its cells
        var remesh = hold.Dirty | hold.Built != null | Wanted.Contains(key);
        Forget(key);
        return remesh;
    }

    /// <summary>Forgets every hold on the chunk.</summary>
    internal void Forget(long key)
    {
        if (_holds.Remove(key, out var hold)) Drop(hold);
        Wanted.Remove(key);
    }

    internal void Clear()
    {
        foreach (var hold in _holds.Values)
            Drop(hold);
        _holds.Clear();
        Wanted.Clear();
    }

    private void Drop(Hold hold)
    {
        if (hold.Built is { } mesh) buffers.Return(mesh);
        hold.Built = null;
    }
}
