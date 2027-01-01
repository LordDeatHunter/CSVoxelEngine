using System.Collections.Generic;

namespace VoxelEngine.Entities.BossMarks;

/// <summary>Things that happened to a boss and wait for the show to answer them, each taken once. What nobody takes (a
/// headless server has no show) is dropped past <see cref="MaxPending"/>.</summary>
internal sealed class PendingList<T> where T : struct
{
    /// <summary>The most it holds.</summary>
    public const int MaxPending = 64;

    private readonly List<T> _pending = [];

    /// <summary>Adds <paramref name="item"/>.</summary>
    public void Add(in T item)
    {
        if (_pending.Count >= MaxPending) _pending.Clear();
        _pending.Add(item);
    }

    /// <summary>True, with the item added last, while there is one.</summary>
    public bool TryTake(out T item)
    {
        item = default;
        if (_pending.Count == 0) return false;
        item = _pending[^1];
        _pending.RemoveAt(_pending.Count - 1);
        return true;
    }
}
