using System;
using System.Collections.Generic;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Paces the rebuilds of chunks away from every focus: one that already shows a mesh starts its next build
/// <see cref="StreamingConfig.FarRemeshIntervalMs"/> after its last at the earliest, so a run of changes to it (water
/// flowing through a cave, neighbors arriving one by one) becomes one build. A first build, and any build within
/// <see cref="StreamingConfig.PromptRemeshRadius"/> of a focus, starts at once. Main thread only.
/// </summary>
internal sealed class RemeshPacer
{
    private readonly PriorityQueue<long, long> _due = new();

    // The keys still waiting; a queue entry whose key is gone was built or forgotten meanwhile
    private readonly HashSet<long> _waiting = [];

    /// <summary>Milliseconds from any start; tests replace it.</summary>
    internal Func<long> Clock { get; set; } = () => Environment.TickCount64;

    /// <summary>Whether a dirty chunk has to wait; if so it is kept here until <see cref="TakeDue"/> hands it back.</summary>
    internal bool Defers(long key, Chunk chunk, float distSq)
    {
        if (!chunk.IsMeshed || distSq <= StreamingConfig.PromptRemeshRadiusSq) return false;
        var due = chunk.MeshStartedAt + StreamingConfig.FarRemeshIntervalMs;
        if (Clock() >= due) return false;
        if (_waiting.Add(key)) _due.Enqueue(key, due);
        return true;
    }

    /// <summary>Stamps the start of a build, which also covers any change the chunk was waiting with.</summary>
    internal void NoteStart(long key, Chunk chunk)
    {
        chunk.MeshStartedAt = Clock();
        _waiting.Remove(key);
    }

    /// <summary>Takes the next chunk whose wait is over.</summary>
    internal bool TakeDue(out long key)
    {
        while (_due.TryPeek(out key, out var due) && due <= Clock())
        {
            _due.Dequeue();
            if (_waiting.Remove(key)) return true;
        }
        return false;
    }

    internal bool IsWaiting(long key) => _waiting.Contains(key);

    internal void Forget(long key) => _waiting.Remove(key);

    internal void Clear()
    {
        _due.Clear();
        _waiting.Clear();
    }
}
