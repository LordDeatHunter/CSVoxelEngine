using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// A multiblock's shape as its anchor's JSON writes it, before any block name is resolved: what every cell of its volume
/// is, authored with the front on north like the model and the boxes. Either a cube of one block
/// (<c>source</c> and <c>size</c>, <see cref="Cube"/>) or drawn layer by layer (<c>layers</c> and <c>key</c>,
/// <see cref="Parse"/>); past this point nothing tells the two apart. <see cref="MultiblockPattern"/> is the same with
/// block ids, once every block is loaded. GL-free.
/// </summary>
public sealed class MultiblockPlan
{
    /// <summary>The character of a cell that is no part of the structure, as in the structure templates.</summary>
    public const char OutsideMark = ' ';

    /// <summary>The character of a cell that must be air.</summary>
    public const char EmptyMark = '.';

    private readonly (MultiblockCellKind Kind, string? Block)[] _cells;

    private MultiblockPlan(VolumeSize size, (MultiblockCellKind Kind, string? Block)[] cells)
    {
        Size = size;
        _cells = cells;
    }

    /// <summary>The volume, its front on north.</summary>
    public VolumeSize Size { get; }

    /// <summary>What the cell at an offset from the volume's low corner is, and the name of its block.</summary>
    public (MultiblockCellKind Kind, string? Block) At(int x, int y, int z) => _cells[Size.IndexOf(x, y, z)];

    /// <summary>Whether the cell at the offset becomes part of the structure.</summary>
    public bool IsPart(int x, int y, int z) => At(x, y, z).Kind is MultiblockCellKind.Block or MultiblockCellKind.Inside;

    /// <summary>A cube of <paramref name="edge"/> cells of one block, whose inside may stay empty.</summary>
    public static MultiblockPlan Cube(int edge, string? block)
    {
        if (!MultiblockShape.IsValidSize(edge))
            throw new ArgumentException(
                $"size {edge}; a multiblock is {MultiblockShape.MinSize}..{MultiblockShape.MaxSize} cells along each edge.");
        var size = VolumeSize.Cube(edge);
        var cells = new (MultiblockCellKind, string?)[size.Count];
        for (var z = 0; z < edge; z++)
        for (var y = 0; y < edge; y++)
        for (var x = 0; x < edge; x++)
        {
            var inside = IsWithin(x) && IsWithin(y) && IsWithin(z);
            cells[size.IndexOf(x, y, z)] = (inside ? MultiblockCellKind.Inside : MultiblockCellKind.Block, block);
        }
        return new MultiblockPlan(size, cells);

        bool IsWithin(int v) => v > 0 && v < edge - 1;
    }

    /// <summary>
    /// Reads a drawn shape: the layers from the ground up, each its rows from the front (north) back, each row its cells
    /// from west to east. A letter stands for a block of <paramref name="key"/>, <see cref="OutsideMark"/> for a cell
    /// that is none of the structure's and <see cref="EmptyMark"/> for one that must be air. Throws an
    /// <see cref="ArgumentException"/> saying what is wrong with a shape that is not a box a state byte holds
    /// (<see cref="MultiblockShape.Fits"/>), has fewer than two blocks, or a letter and a key that do not match.
    /// </summary>
    public static MultiblockPlan Parse(string[][] layers, IReadOnlyDictionary<string, string>? key)
    {
        if (layers.Length == 0 || layers[0].Length == 0 || layers[0][0].Length == 0)
            throw new ArgumentException("layers that hold no cell.");
        var size = new VolumeSize(layers[0][0].Length, layers.Length, layers[0].Length);
        if (!MultiblockShape.Fits(size))
            throw new ArgumentException(
                $"layers of {size} cells; a cell's offset takes six bits of its state byte, so a side has at most {MultiblockShape.MaxSize}, or the front {MultiblockShape.MaxLength} with at most {MultiblockShape.MaxLongHeight} layers.");
        if (layers.Any(rows => rows.Length != size.Z || rows.Any(row => row.Length != size.X)))
            throw new ArgumentException($"layers that are not all {size.Z} rows of {size.X} cells.");

        var unused = new HashSet<string>(key?.Keys ?? []);
        var cells = new (MultiblockCellKind, string?)[size.Count];
        for (var y = 0; y < size.Y; y++)
        for (var z = 0; z < size.Z; z++)
        for (var x = 0; x < size.X; x++)
        {
            var mark = layers[y][z][x];
            cells[size.IndexOf(x, y, z)] = mark switch
            {
                OutsideMark => (MultiblockCellKind.Outside, null),
                EmptyMark => (MultiblockCellKind.Empty, null),
                _ when key != null && key.TryGetValue(mark.ToString(), out var block) => (MultiblockCellKind.Block, block),
                _ => throw new ArgumentException($"'{mark}' in its layers, which its key does not name."),
            };
            unused.Remove(mark.ToString());
        }
        if (unused.Count > 0)
            throw new ArgumentException($"'{unused.First()}' in its key, which no layer uses.");
        var plan = new MultiblockPlan(size, cells);
        if (cells.Count(c => c.Item1 == MultiblockCellKind.Block) < 2)
            throw new ArgumentException("fewer than two blocks; a structure of one block is just a block.");
        return plan;
    }
}
