using System;

namespace VoxelEngine.Lod;

/// <summary>
/// The index ranges of one region mesh that currently draw: each run is a first index and a count, relative to the
/// mesh's slice, and one indirect command. Adjacent ranges merge as they are appended, so a fully visible region is
/// one run and a region its finer level half covers is a few. GL-free.
/// </summary>
internal sealed class LodDrawRuns
{
    private int[] _first = new int[4];
    private int[] _count = new int[4];

    internal int Count { get; private set; }

    internal int First(int run) => _first[run];

    internal int Length(int run) => _count[run];

    internal void Clear() => Count = 0;

    /// <summary>Adds indices [<paramref name="first"/>, <paramref name="first"/> + <paramref name="count"/>), merged
    /// into the last run when it ends where this one starts.</summary>
    internal void Append(int first, int count)
    {
        if (count <= 0) return;
        if (Count > 0 && _first[Count - 1] + _count[Count - 1] == first)
        {
            _count[Count - 1] += count;
            return;
        }

        if (Count == _first.Length)
        {
            Array.Resize(ref _first, Count * 2);
            Array.Resize(ref _count, Count * 2);
        }

        _first[Count] = first;
        _count[Count] = count;
        Count++;
    }

    /// <summary>Whether both hold exactly the same runs.</summary>
    internal bool SameAs(LodDrawRuns other)
    {
        if (Count != other.Count) return false;
        for (var i = 0; i < Count; i++)
            if (_first[i] != other._first[i] || _count[i] != other._count[i]) return false;
        return true;
    }

    internal void CopyFrom(LodDrawRuns other)
    {
        Clear();
        for (var i = 0; i < other.Count; i++) Append(other._first[i], other._count[i]);
    }
}
