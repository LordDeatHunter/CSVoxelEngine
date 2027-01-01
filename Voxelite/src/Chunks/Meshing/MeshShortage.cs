using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks.Streaming;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// What the near chunks do when the GPU has no memory for their meshes and giving up the far LOD was not enough: the
/// nearest chunks show, the farthest ones wait. A chunk that finds no room takes that of one farther out, and one with
/// nothing farther out to take from waits here instead of in the finished queue, which would hold back the builds of nearer
/// chunks. Those that wait are built again once there is room or they came nearer. Main thread only.
/// </summary>
internal sealed class MeshShortage(ChunkRenderLists renderLists)
{
    private readonly Dictionary<long, Vector3> _waiting = [];
    private readonly List<(float DistSq, long Key)> _order = [];
    private long _since, _lastMiss, _retryAt;

    /// <summary>Whether chunks wait and it is time to try them again.</summary>
    internal bool IsRetryDue(long now) => _waiting.Count > 0 && now >= _retryAt;

    /// <summary>Notes a mesh that found no room at <paramref name="now"/>, in milliseconds; whether the near chunks have to
    /// settle it among themselves, since the far LOD had its time.</summary>
    internal bool Miss(long now)
    {
        if (_waiting.Count == 0 && now - _lastMiss > StreamingConfig.ShortageOverMilliseconds) _since = now;
        _lastMiss = now;
        return now - _since >= StreamingConfig.ShortageFarLandMilliseconds;
    }

    /// <summary>Takes the mesh of the farthest chunk that is clearly farther out than <paramref name="distSq"/>; false when
    /// there is none.</summary>
    internal bool TakeFromFarther(Vector3[] foci, float distSq)
    {
        Chunk? farthest = null;
        var most = MathF.Sqrt(distSq) + StreamingConfig.ShortageMarginChunks;
        most *= most;
        foreach (var chunk in renderLists.Renderable)
        {
            var at = StreamingFocus.MinDistanceSquared(foci, chunk.Position);
            if (at <= most) continue;
            most = at;
            farthest = chunk;
        }

        if (farthest == null) return false;
        renderLists.RemoveRenderable(farthest);
        farthest.DropMesh();
        Wait(farthest);
        return true;
    }

    internal void Wait(Chunk chunk) => _waiting[ChunkKey.Pack(chunk.Position)] = chunk.Position;

    internal void Forget(long key) => _waiting.Remove(key);

    internal void Clear()
    {
        _waiting.Clear();
        _since = _lastMiss = _retryAt = 0;
    }

    /// <summary>Hands the nearest waiting chunks to <paramref name="rebuild"/>, when <see cref="IsRetryDue"/>: all of them in turn while
    /// <paramref name="hasRoom"/>, else those that are nearer now than a chunk that shows.</summary>
    internal void Retry(Vector3[] foci, long now, Func<bool> hasRoom, Action<long> rebuild)
    {
        _retryAt = now + StreamingConfig.ShortageRetryMilliseconds;

        var reach = float.PositiveInfinity;
        if (!hasRoom())
        {
            var farthest = 0f;
            foreach (var chunk in renderLists.Renderable)
                farthest = MathF.Max(farthest, StreamingFocus.MinDistanceSquared(foci, chunk.Position));
            reach = MathF.Max(0, MathF.Sqrt(farthest) - StreamingConfig.ShortageMarginChunks);
        }

        foreach (var (key, position) in _waiting) _order.Add((StreamingFocus.MinDistanceSquared(foci, position), key));
        _order.Sort();
        for (var i = 0; i < _order.Count && i < StreamingConfig.ShortageRetriesAtOnce && _order[i].DistSq < reach * reach; i++)
        {
            _waiting.Remove(_order[i].Key);
            rebuild(_order[i].Key);
        }
        _order.Clear();
    }
}
