using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Lod;

namespace VoxelEngine.Networking;

/// <summary>Bounded main-thread coalescing of the far-LOD regions whose column records changed since the last
/// drain: the server tells its clients to re-ask for them.</summary>
internal sealed class LodEditInvalidations
{
    internal const int MaxPending = 512;
    private readonly HashSet<LodTransfer.Key> _keys = [];
    internal int Generation { get; private set; }
    internal bool All { get; private set; }
    internal int Count => _keys.Count;

    /// <summary>Records that chunk column (<paramref name="cx"/>, <paramref name="cz"/>) changed on <paramref name="levels"/> (bit l for
    /// level l): the region holding it on each of those levels is stale (a region reads only its own columns).</summary>
    internal void AddColumn(int cx, int cz, int levels)
    {
        Generation = Generation == int.MaxValue ? 1 : Generation + 1;
        if (All) return;
        for (var level = 0; level < LodRegion.Levels.Length; level++)
        {
            if ((levels >> level & 1) == 0) continue;
            var span = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
            _keys.Add(new LodTransfer.Key(level, MathUtils.FloorDiv(cx, span), MathUtils.FloorDiv(cz, span)));
            if (_keys.Count <= MaxPending) continue;
            _keys.Clear();
            All = true;
            return;
        }
    }

    internal void Drain(Action<LodTransfer.Key, int> send)
    {
        if (All) send(new LodTransfer.Key(-1, 0, 0), Generation);
        else foreach (var key in _keys) send(key, Generation);
        _keys.Clear();
        All = false;
    }

    internal bool Affects(LodTransfer.Key key) => All || _keys.Contains(key);
    internal void Clear() { _keys.Clear(); All = false; Generation = 0; }
}
