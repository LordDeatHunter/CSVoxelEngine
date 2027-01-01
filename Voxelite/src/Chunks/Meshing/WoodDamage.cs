using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The permanent chop damage of the natural trunk cells the local player is cutting: per world cell,
/// the damage dealt so far and the side face the first hit landed on. Damage on a natural tree
/// (never a placed, detached log) is kept, not reset when the player stops, so a half-felled tree stays
/// half-felled, and it is saved with the world. The mesher reads it (on its pool threads) when it emits a
/// full-cube wood cell, so a damaged cell is drawn with a full-width, low slit cut into its hit face that
/// gets deeper as the damage rises (<see cref="TreeWoodEmitter.EmitEaten"/>); the hitbox and collision
/// stay the whole cube. Per world, owned by <see cref="ChunkManager"/>, written on the main thread by the local
/// player's mining, on a server by its players' (<see cref="Interaction.MinedDamage"/>), and on a client by the server's
/// <c>BlockDamage</c> frames as well as its own predicted mining. Every other block's damage is <see cref="BlockWear"/>.
/// </summary>
public sealed class WoodDamage
{
    /// <summary>The deepest the slit goes, in pixels of the 16 across a cell (a thin core of wood stays while the block stands).</summary>
    public const int MaxDepthPx = 14;

    /// <summary>The face stored for a hit that was not on a side (top or bottom): the cell shows no bite.</summary>
    public const int NoFace = 4;

    /// <summary>One damaged cell: its damage and its bite face (0..3, or <see cref="NoFace"/>).</summary>
    public readonly record struct Entry(float Damage, int Face);

    private readonly ConcurrentDictionary<long, Entry> _cells = new();
    private int _version;

    // The entry count, kept beside the dictionary because the mesher asks "any damage at all?" for every wood cell:
    // ConcurrentDictionary.IsEmpty (and Count) take every bucket lock when the dictionary is empty, which is most of
    // the time, so the mesh workers queued on those locks (PERF.md G12). TryAdd and TryRemove are the only ways in
    // and out, so the count matches the dictionary once the writes settle.
    private int _count;

    /// <summary>Moves on every change, so an autosave can skip rewriting the file while it stands still.</summary>
    public int Version => Volatile.Read(ref _version);

    /// <summary>Whether any cell holds damage.</summary>
    public bool IsEmpty => Volatile.Read(ref _count) == 0;

    /// <summary>
    /// How deep, in pixels, the slit of a block that has taken <paramref name="damage"/> of
    /// <paramref name="hardness"/> goes: 0 untouched, at least 1 after any damage, rising with it, and
    /// <see cref="MaxDepthPx"/> only at full damage (the block is gone by then).
    /// </summary>
    public static int BiteDepthPx(float damage, float hardness)
    {
        if (hardness <= 0f || damage <= 0f) return 0;
        var share = Math.Clamp(damage / hardness, 0f, 1f);
        return Math.Clamp((int)MathF.Ceiling(share * MaxDepthPx), 1, MaxDepthPx);
    }

    /// <summary>
    /// Records that the cell has taken <paramref name="damage"/> in all (absolute, not a delta). The bite face
    /// is kept from the first hit that had a side; <paramref name="face"/> (0..3, else <see cref="NoFace"/>)
    /// only fills it in. Returns whether the stored entry changed.
    /// </summary>
    public bool Set(int x, int y, int z, float damage, int face)
    {
        var key = CellKey.Pack(x, y, z);
        if (damage <= 0f) return Remove(key);
        var keep = _cells.TryGetValue(key, out var old) && old.Face != NoFace ? old.Face : face is >= 0 and < NoFace ? face : NoFace;
        var next = new Entry(damage, keep);
        if (_cells.TryGetValue(key, out old) && old == next) return false;
        if (_cells.TryAdd(key, next)) Interlocked.Increment(ref _count);
        else _cells[key] = next;
        Interlocked.Increment(ref _version);
        return true;
    }

    /// <summary>The cell's entry, false when it holds no damage. Lock-free: the mesh workers ask it for every wood cell.</summary>
    public bool TryGet(int x, int y, int z, out Entry entry)
    {
        entry = default;
        return Volatile.Read(ref _count) != 0 && _cells.TryGetValue(CellKey.Pack(x, y, z), out entry);
    }

    /// <summary>Forgets the cell's damage (the block is gone). Returns whether it held any.</summary>
    public bool Clear(int x, int y, int z) => Remove(CellKey.Pack(x, y, z));

    private bool Remove(long key)
    {
        if (!_cells.TryRemove(key, out _)) return false;
        Interlocked.Decrement(ref _count);
        Interlocked.Increment(ref _version);
        return true;
    }

    /// <summary>Every damaged cell as (packed cell key, entry), for the save.</summary>
    public IReadOnlyList<(long Key, Entry Entry)> Export()
    {
        var list = new List<(long, Entry)>(_cells.Count);
        foreach (var pair in _cells) list.Add((pair.Key, pair.Value));
        return list;
    }

    /// <summary>Merges saved entries in: an entry already present (damage dealt since) is kept.</summary>
    public void Import(IEnumerable<(long Key, Entry Entry)> entries)
    {
        foreach (var (key, entry) in entries)
        {
            if (entry.Damage <= 0f || !_cells.TryAdd(key, entry)) continue;
            Interlocked.Increment(ref _count);
            Interlocked.Increment(ref _version);
        }
    }
}
