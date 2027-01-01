using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Streaming;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Which chunks mesh the crystals and ore rocks on their faces (<see cref="FaceCluster"/>): only those within
/// <see cref="StreamingConfig.ClusterRadius"/> of a focus. A chunk farther off is built bare, since nearly every ore in the
/// load sphere sits in a cave nobody looks into, and its rocks took a gigabyte of geometry. The bare chunks that left
/// something out are remembered and meshed again when a focus comes within reach. One that falls out of reach keeps
/// what it has until something else remeshes it, so walking back and forth over the edge builds nothing. Main thread only.
/// </summary>
internal sealed class ClusterReach
{
    // Chunks showing a mesh that left clusters out, by packed key
    private readonly HashSet<long> _bare = [];
    private Vector3[] _foci = [];

    /// <summary>Whether a build of the chunk at <paramref name="chunkPos"/> grows its clusters. With no focus yet, every one does.</summary>
    internal bool Covers(Vector3 chunkPos) =>
        _foci.Length == 0 || StreamingFocus.WithinRadius(_foci, chunkPos, StreamingConfig.ClusterRadiusSq);

    /// <summary>Takes this frame's foci. When they moved, queues every bare chunk now within reach on
    /// <paramref name="dirty"/>; it stays remembered until a build with its clusters is shown.</summary>
    internal void Follow(Vector3[] foci, ConcurrentQueue<long> dirty)
    {
        // A new array is published only when a focus crossed a chunk border (StreamingFocus)
        if (ReferenceEquals(foci, _foci)) return;
        _foci = foci;
        foreach (var key in _bare)
            if (Covers(ChunkKey.ToVector3(key)))
                dirty.Enqueue(key);
    }

    /// <summary>Records what the mesh a chunk now shows left out. Returns whether it has to be built again: a focus came
    /// within reach while the bare build ran.</summary>
    internal bool NoteShown(long key, Vector3 chunkPos, bool leftOut)
    {
        if (!leftOut)
        {
            _bare.Remove(key);
            return false;
        }

        _bare.Add(key);
        return Covers(chunkPos);
    }

    internal void Forget(long key) => _bare.Remove(key);

    internal void Clear()
    {
        _bare.Clear();
        _foci = [];
    }
}
