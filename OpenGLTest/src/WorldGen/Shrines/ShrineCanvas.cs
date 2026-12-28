using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Shrines;

/// <summary>
/// The cells of one shrine while it is built, kept by the chunk they lie in. A later write takes a cell over from an
/// earlier one. <see cref="Freeze"/> packs them into what the chunks copy, so a shrine is one thing cut at the chunk
/// borders and never built twice.
/// </summary>
internal sealed class ShrineCanvas(ulong hash)
{
    private readonly Dictionary<(int X, int Y, int Z), Dictionary<int, int>> _chunks = [];

    internal ulong Hash { get; } = hash;

    internal void Set((int X, int Y, int Z) at, ushort id, byte state = 0)
    {
        var key = KeyOf(at);
        if (!_chunks.TryGetValue(key, out var cells)) _chunks[key] = cells = [];
        cells[IndexOf(at)] = StructureCell.Pack(id, state);
    }

    internal void Clear((int X, int Y, int Z) at) => Set(at, BlockType.Air);

    /// <summary>The block written at the cell, or null where the shrine leaves the world as it is.</summary>
    internal ushort? BlockAt((int X, int Y, int Z) at) =>
        _chunks.TryGetValue(KeyOf(at), out var cells) && cells.TryGetValue(IndexOf(at), out var cell)
            ? StructureCell.BlockOf(cell) : null;

    /// <summary>Whether the shrine puts a whole block at the cell, which roots and vines can hold on to.</summary>
    internal bool IsWall((int X, int Y, int Z) at) => BlockAt(at) is { } id && BlockType.FullCubeById[id];

    /// <summary>0..1, the cell's own roll in this shrine; <paramref name="salt"/> tells one question from another.</summary>
    internal float Roll((int X, int Y, int Z) at, int salt) =>
        SplitMix64.Unit(Hash ^ SplitMix64.Hash(at.X, at.Z, at.Y * 31 + salt), salt);

    /// <summary>A wall block, weathered by the cell's roll: <paramref name="damp"/> is the share that moss has taken.</summary>
    internal void Wall((int X, int Y, int Z) at, float damp = 0.12f)
    {
        var roll = Roll(at, 1);
        Set(at, roll < damp ? ShrinePalette.Mossy : roll < damp + 0.13f ? ShrinePalette.Cracked : ShrinePalette.Stone);
    }

    internal Dictionary<(int X, int Y, int Z), (ushort Index, int Cell)[]> Freeze()
    {
        var frozen = new Dictionary<(int X, int Y, int Z), (ushort, int)[]>(_chunks.Count);
        foreach (var (key, cells) in _chunks)
        {
            var packed = new (ushort, int)[cells.Count];
            var i = 0;
            foreach (var (index, cell) in cells) packed[i++] = ((ushort)index, cell);
            frozen[key] = packed;
        }
        return frozen;
    }

    private static (int, int, int) KeyOf((int X, int Y, int Z) at) =>
        (at.X >> Chunk.SizeShift, at.Y >> Chunk.SizeShift, at.Z >> Chunk.SizeShift);

    private static int IndexOf((int X, int Y, int Z) at) =>
        Chunk.Idx(at.X & Chunk.SizeMask, at.Y & Chunk.SizeMask, at.Z & Chunk.SizeMask);
}
