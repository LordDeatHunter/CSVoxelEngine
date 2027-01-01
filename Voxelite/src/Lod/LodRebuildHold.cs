using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.Lod;

/// <summary>
/// The far-LOD regions whose rebuild waits: water spreading through caves changes a region several times a second, and
/// nobody sees most of it. A region is held while it draws nothing and lies
/// <see cref="LodConfig.RebuildHoldMarginChunks"/> inside the reach of the chunks, so walking away releases it before its
/// chunks go; and one that draws is rebuilt at once for a first change, then at most every
/// <see cref="LodConfig.RebuildIntervalSeconds"/>. Main thread only.
/// </summary>
/// <param name="regions">The loaded regions.</param>
/// <param name="rebuild">Has a region rebuilt.</param>
internal sealed class LodRebuildHold(ConcurrentDictionary<(int Level, int X, int Z), LodRegion> regions,
    Action<(int Level, int X, int Z)> rebuild)
{
    private const int Reach = StreamingConfig.ChunkRadius - LodConfig.RebuildHoldMarginChunks;

    private readonly HashSet<(int Level, int X, int Z)> _held = [];

    // When each region's last rebuild was let through, on the clock Advance runs
    private readonly Dictionary<(int Level, int X, int Z), double> _rebuiltAt = [];
    private double _now;

    /// <summary>The camera's chunk column, or null without a camera (a server), where nothing is ever held.</summary>
    internal (int X, int Z)? Column { get; set; }

    internal void Advance(double seconds) => _now += seconds;

    /// <summary>Holds the rebuild of <paramref name="key"/> if it can wait; false when it is due now.</summary>
    internal bool TryHold((int Level, int X, int Z) key)
    {
        if (Column is not { } column || !regions.TryGetValue(key, out var region)) return false;
        if (CanWait(key, region, column))
        {
            _held.Add(key);
            return true;
        }

        _rebuiltAt[key] = _now;
        return false;
    }

    /// <summary>Has every held region that can wait no longer rebuilt.</summary>
    internal void Release()
    {
        foreach (var key in _held)
        {
            if (Column is { } column && regions.TryGetValue(key, out var region) && CanWait(key, region, column)) continue;
            _held.Remove(key);
            _rebuiltAt[key] = _now;
            rebuild(key);
        }
    }

    /// <summary>The region is gone: it is built from scratch if it comes back.</summary>
    internal void Forget((int Level, int X, int Z) key)
    {
        _held.Remove(key);
        _rebuiltAt.Remove(key);
    }

    internal void Clear()
    {
        _held.Clear();
        _rebuiltAt.Clear();
    }

    private bool CanWait((int Level, int X, int Z) key, LodRegion region, (int X, int Z) column) =>
        IsHidden(key, region, column)
        || (_rebuiltAt.TryGetValue(key, out var at) && _now - at < LodConfig.RebuildIntervalSeconds);

    private static bool IsHidden((int Level, int X, int Z) key, LodRegion region, (int X, int Z) column)
    {
        if (region.OpaqueRuns.Count > 0 || region.WaterRuns.Count > 0) return false;
        // The region's farthest column
        var span = region.SizeBlocks / Chunk.Size;
        var dx = Math.Max(Math.Abs(key.X * span - column.X), Math.Abs(key.X * span + span - 1 - column.X));
        var dz = Math.Max(Math.Abs(key.Z * span - column.Z), Math.Abs(key.Z * span + span - 1 - column.Z));
        return dx * dx + dz * dz <= Reach * Reach;
    }
}
