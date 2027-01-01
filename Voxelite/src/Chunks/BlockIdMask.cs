using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Chunks;

/// <summary>
/// A fixed set of block ids as one flag per id, for the tests a sweep over every loaded chunk repeats per palette entry
/// and per cell (<see cref="PaletteSweep"/>): a <see cref="HashSet{T}"/> lookup per entry made one sweep of a 17,000-chunk
/// ring cost 4-11 ms on the main thread.
/// </summary>
public sealed class BlockIdMask
{
    private readonly bool[] _holds;

    public BlockIdMask(IEnumerable<ushort> ids)
    {
        var list = ids.ToList();
        _holds = new bool[list.Count == 0 ? 0 : list.Max() + 1];
        foreach (var id in list) _holds[id] = true;
        IsEmpty = list.Count == 0;
        IsSwept = list.TrueForAll(id => id < BlockType.SweptById.Length && BlockType.SweptById[id]);
    }

    /// <summary>Whether the set holds no id.</summary>
    public bool IsEmpty { get; }

    /// <summary>Whether every id of the set is one the palette sweeps index (<see cref="BlockType.SweptById"/>).</summary>
    public bool IsSwept { get; }

    public bool Contains(ushort id) => id < _holds.Length && _holds[id];
}
