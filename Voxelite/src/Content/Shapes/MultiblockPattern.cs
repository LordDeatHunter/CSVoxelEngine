using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// How a multiblock is built, the one thing every structure rule asks: which block goes into every cell of its volume,
/// which of those cells become the structure, which one is its anchor, and what each turns back into. Compiled from the
/// anchor's <see cref="MultiblockPlan"/> once every block is loaded (<see cref="BlockType.Multiblock"/>), a cube of one
/// block and a drawn shape alike.
///
/// <para>
/// Three ways to name a cell: by its offset from the volume's low corner, authored (<see cref="At"/>) or turned to a
/// facing (<see cref="CellsAt"/>, what a cell's state byte holds), and by a builder's steps to the right, up and back from
/// the front bottom left corner (<see cref="CellAt"/>, for the plan in a book and the ghost in the world). The wiki's
/// structure page derives the same layers from the same JSON. GL-free.
/// </para>
/// </summary>
public sealed class MultiblockPattern
{
    /// <summary>One cell: what it is and the block it takes (0 for one that takes none).</summary>
    public readonly record struct Cell(MultiblockCellKind Kind, ushort Id)
    {
        /// <summary>Whether it becomes part of the structure.</summary>
        public bool IsPart => Kind is MultiblockCellKind.Block or MultiblockCellKind.Inside;

        /// <summary>Whether it may be left empty instead (the inside of a cube).</summary>
        public bool Optional => Kind == MultiblockCellKind.Inside;

        /// <summary>The block it turns back into with the structure gone; the inside of a cube is left empty.</summary>
        public ushort RevertedId => Kind == MultiblockCellKind.Block ? Id : BlockType.Air;
    }

    /// <summary>One cell of the structure as it stands turned to a facing: its offset from the anchor's cell, the state
    /// byte it carries and what it was built of.</summary>
    public readonly record struct Placed(int X, int Y, int Z, byte State, Cell Cell)
    {
        /// <summary>Whether this is the anchor's own cell.</summary>
        public bool IsAnchor => X == 0 && Y == 0 && Z == 0;

        /// <summary>The offset from the anchor as a vector.</summary>
        public Vector3 Offset => new(X, Y, Z);
    }

    /// <summary>One block of the build: how many the structure needs, and how many more it has room for inside.</summary>
    public readonly record struct Material(ushort Id, int Required, int Optional);

    // Everything about the pattern turned to one facing
    private sealed record Turn(VolumeSize Size, (int X, int Y, int Z) Anchor, Placed[] Parts, (int X, int Y, int Z)[] Empties);

    private readonly Cell[] _cells;
    private readonly Turn[] _turns = new Turn[4];

    /// <summary>Compiles <paramref name="plan"/> for <paramref name="anchor"/>, each block name through
    /// <paramref name="idOf"/>.</summary>
    public MultiblockPattern(BlockType anchor, MultiblockPlan plan, Func<string?, ushort> idOf)
    {
        Anchor = anchor;
        Size = plan.Size;
        _cells = new Cell[Size.Count];
        for (var z = 0; z < Size.Z; z++)
        for (var y = 0; y < Size.Y; y++)
        for (var x = 0; x < Size.X; x++)
        {
            var (kind, block) = plan.At(x, y, z);
            _cells[Size.IndexOf(x, y, z)] =
                new Cell(kind, kind is MultiblockCellKind.Block or MultiblockCellKind.Inside ? idOf(block) : BlockType.Air);
        }
        for (var facing = 0; facing < _turns.Length; facing++) _turns[facing] = TurnTo(facing);
        Materials = Steps().Select(s => CellAt(s.Right, s.Up, s.Back)).Where(cell => cell.IsPart).GroupBy(cell => cell.Id)
            .Select(cells => new Material(cells.Key, cells.Count(c => !c.Optional), cells.Count(c => c.Optional))).ToList();
    }

    /// <summary>The structure's anchor block, whose name and texts are the structure's.</summary>
    public BlockType Anchor { get; }

    /// <summary>The volume, its front on north.</summary>
    public VolumeSize Size { get; }

    /// <summary>Whether it is longer than <see cref="MultiblockShape.MaxSize"/> cells along its front: its cells' state
    /// bytes hold their offsets the long way (<see cref="Multiblock.EncodeLongState"/>), and each cell draws its own piece of
    /// the model (<see cref="BlockType.MultiblockCellModels"/>), since one cell's chunk could be out of view, or its light
    /// another, far from the other end.</summary>
    public bool IsLong => Size.X > MultiblockShape.MaxSize;

    /// <summary>What the structure takes, one entry per block, the lowest layer's first.</summary>
    public IReadOnlyList<Material> Materials { get; }

    /// <summary>How many cells must be air for it to form.</summary>
    public int EmptyCount => _turns[0].Empties.Length;

    /// <summary>The authored cell at an offset from the volume's low corner.</summary>
    public Cell At(int x, int y, int z) => _cells[Size.IndexOf(x, y, z)];

    /// <summary>What goes into the cell that many steps right, up and back from the front bottom left corner. A builder in
    /// front of a north front looks south, so their right is west.</summary>
    public Cell CellAt(int right, int up, int back) => At(Size.X - 1 - right, up, back);

    /// <summary>Every cell's steps, a layer at a time from the ground up.</summary>
    public IEnumerable<(int Right, int Up, int Back)> Steps()
    {
        for (var up = 0; up < Size.Y; up++)
        for (var back = 0; back < Size.Z; back++)
        for (var right = 0; right < Size.X; right++)
            yield return (right, up, back);
    }

    /// <summary>The volume's size turned to <paramref name="facing"/>.</summary>
    public VolumeSize SizeAt(int facing) => _turns[facing].Size;

    /// <summary>
    /// The cells of the structure turned to <paramref name="facing"/>, X fastest, then Y, then Z, so the anchor, the first
    /// of them, is always handled before its parts. Every structure write and every integrity check walks this.
    /// </summary>
    public ReadOnlySpan<Placed> CellsAt(int facing) => _turns[facing].Parts;

    /// <summary>The cells that must be air for the structure to form, as offsets from the anchor's.</summary>
    public ReadOnlySpan<(int X, int Y, int Z)> EmptiesAt(int facing) => _turns[facing].Empties;

    /// <summary>
    /// The anchor's own offset from the volume's low corner when turned to <paramref name="facing"/>: the low corner itself
    /// (zero) whenever a block of the structure stands there, as in every cube.
    /// </summary>
    public (int X, int Y, int Z) AnchorAt(int facing) => _turns[facing].Anchor;

    /// <summary>The low corner of the volume whose anchor stands at <paramref name="anchor"/>, from which its model, its
    /// layout and its boxes are measured.</summary>
    public Vector3 OriginOf(Vector3 anchor, int facing)
    {
        var (x, y, z) = AnchorAt(facing);
        return anchor - new Vector3(x, y, z);
    }

    /// <summary>The world point of <paramref name="local"/>, authored in volume cell space with the front on north, in the
    /// structure whose anchor stands at <paramref name="anchor"/>.</summary>
    public Vector3 ToWorld(Vector3 anchor, int facing, Vector3 local) =>
        OriginOf(anchor, facing) + MultiblockShape.RotatePoint(local, facing, Size);

    /// <summary>The state byte of the structure's cell at an offset from the low corner of the volume turned to
    /// <paramref name="facing"/>.</summary>
    public byte StateOf(int facing, int x, int y, int z) =>
        IsLong ? Multiblock.EncodeLongState(facing, x, y, z) : Multiblock.EncodeState(facing, x, y, z);

    /// <summary>The facing and the offset <see cref="StateOf"/> packed.</summary>
    public (int Facing, int X, int Y, int Z) OffsetOf(byte state)
    {
        int facing, x, y, z;
        if (IsLong) Multiblock.DecodeLongState(state, out facing, out x, out y, out z);
        else Multiblock.DecodeState(state, out facing, out x, out y, out z);
        return (facing, x, y, z);
    }

    /// <summary>The cell a state byte of the structure names (<see cref="OffsetOf"/>), or null when it names
    /// none of the structure's.</summary>
    public Cell? CellOf(byte state)
    {
        var (facing, x, y, z) = OffsetOf(state);
        return PartAt(facing, x, y, z);
    }

    /// <summary>The structure's cell at an offset from the low corner of the volume turned to <paramref name="facing"/>,
    /// or null where it has none.</summary>
    public Cell? PartAt(int facing, int x, int y, int z)
    {
        if (!SizeAt(facing).Contains(x, y, z)) return null;
        var (ax, ay, az) = Authored(facing, x, y, z);
        return At(ax, ay, az) is { IsPart: true } cell ? cell : null;
    }

    /// <summary>
    /// Whether a finished build of <paramref name="other"/> also holds a whole build of this one, whichever way either
    /// faces: then a click on it could not tell which is meant. An ordinary building block may well be in two structures;
    /// one structure inside the other may not (<see cref="BlockLinkResolver"/> refuses it).
    /// </summary>
    public bool FitsInside(MultiblockPattern other)
    {
        for (var facing = 0; facing < _turns.Length; facing++)
        {
            var size = SizeAt(facing);
            for (var z = 0; z <= other.Size.Z - size.Z; z++)
            for (var y = 0; y <= other.Size.Y - size.Y; y++)
            for (var x = 0; x <= other.Size.X - size.X; x++)
                if (FitsAt(other, facing, x, y, z))
                    return true;
        }
        return false;
    }

    // Whether every block this one asks for, turned to facing and moved by the offset, is one the other is built of there,
    // and every cell it wants empty is not one of the other's blocks
    private bool FitsAt(MultiblockPattern other, int facing, int dx, int dy, int dz)
    {
        var (ox, oy, oz) = AnchorAt(facing);
        foreach (var part in CellsAt(facing))
        {
            if (part.Cell.Optional) continue;
            var there = other.At(part.X + ox + dx, part.Y + oy + dy, part.Z + oz + dz);
            if (!there.IsPart || there.Id != part.Cell.Id) return false;
        }
        foreach (var (x, y, z) in EmptiesAt(facing))
            if (other.At(x + ox + dx, y + oy + dy, z + oz + dz).Kind == MultiblockCellKind.Block)
                return false;
        return true;
    }

    private Turn TurnTo(int facing)
    {
        var size = Size.Turned(facing);
        var parts = new List<Placed>();
        var empties = new List<(int X, int Y, int Z)>();
        (int X, int Y, int Z) anchor = default;
        for (var z = 0; z < size.Z; z++)
        for (var y = 0; y < size.Y; y++)
        for (var x = 0; x < size.X; x++)
        {
            var (ax, ay, az) = Authored(facing, x, y, z);
            var cell = At(ax, ay, az);
            if (cell.Kind == MultiblockCellKind.Empty) empties.Add((x, y, z));
            if (!cell.IsPart) continue;
            if (parts.Count == 0) anchor = (x, y, z);
            parts.Add(new Placed(x - anchor.X, y - anchor.Y, z - anchor.Z, StateOf(facing, x, y, z), cell));
        }
        return new Turn(size, anchor, [.. parts],
            [.. empties.Select(e => (e.X - anchor.X, e.Y - anchor.Y, e.Z - anchor.Z))]);
    }

    // The authored cell that stands at an offset of the volume turned to facing: the turn of HorizontalFacing.RotatePoint
    // undone, on whole cells
    private (int X, int Y, int Z) Authored(int facing, int x, int y, int z) => facing switch
    {
        1 => (Size.X - 1 - x, y, Size.Z - 1 - z),
        2 => (Size.X - 1 - z, y, x),
        3 => (z, y, Size.Z - 1 - x),
        _ => (x, y, z),
    };
}
