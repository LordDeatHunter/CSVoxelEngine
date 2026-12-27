using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// The shape of a multiblock whose silhouette is not its full cells: the anchor's
/// <c>multiblock.boxes</c> (axis-aligned boxes in volume cell space, authored with the
/// front on north like the model) turned to each facing and cut up per cell, so every cell of the
/// structure answers the raycast, the outline, the break overlay and body collision with the piece
/// of the shape that lies inside it. Built once at load, so <see cref="At"/> never allocates.
/// GL-free and pure.
/// </summary>
public static class MultiblockBoxes
{
    // A clipped piece thinner than this is a box that only touches the cell's face
    private const float MinExtent = 1e-4f;

    /// <summary>
    /// The per-cell boxes of <paramref name="plan"/>'s volume shaped by <paramref name="boxes"/>, indexed by facing and
    /// then by <see cref="VolumeSize.IndexOf"/> in the volume turned to it, each box in its own cell's 0..1 space; empty
    /// for a cell that is none of the structure's. Throws an <see cref="ArgumentException"/> when a box leaves the volume,
    /// reaches into a cell that is none of the structure's (nothing there would answer for it), or a cell of the
    /// structure ends up with no box at all: such a cell could be neither aimed at nor mined.
    /// </summary>
    public static BlockHitbox[][][] Build(BlockHitbox[] boxes, MultiblockPlan plan)
    {
        var size = plan.Size;
        foreach (var box in boxes)
            if (Vector3.Clamp(box.Min, Vector3.Zero, size.Extent) != box.Min
                || Vector3.Clamp(box.Max, Vector3.Zero, size.Extent) != box.Max)
                throw new ArgumentException($"a box from {box.Min} to {box.Max}, outside the {size} volume.");
        for (var z = 0; z < size.Z; z++)
        for (var y = 0; y < size.Y; y++)
        for (var x = 0; x < size.X; x++)
        {
            var filled = ClipToCell(boxes, new Vector3(x, y, z)).Length > 0;
            if (filled == plan.IsPart(x, y, z)) continue;
            throw new ArgumentException(filled
                ? $"a box reaching into the cell at [{x}, {y}, {z}], which is no part of the structure."
                : $"no box in the cell at [{x}, {y}, {z}]; every cell of the structure needs a piece of the shape.");
        }

        var table = new BlockHitbox[4][][];
        for (var facing = 0; facing < 4; facing++)
        {
            var turned = new BlockHitbox[boxes.Length];
            for (var i = 0; i < boxes.Length; i++)
            {
                var a = MultiblockShape.RotatePoint(boxes[i].Min, facing, size);
                var b = MultiblockShape.RotatePoint(boxes[i].Max, facing, size);
                turned[i] = new BlockHitbox(Vector3.Min(a, b), Vector3.Max(a, b));
            }

            var turnedSize = size.Turned(facing);
            var cells = new BlockHitbox[turnedSize.Count][];
            for (var z = 0; z < turnedSize.Z; z++)
            for (var y = 0; y < turnedSize.Y; y++)
            for (var x = 0; x < turnedSize.X; x++)
                cells[turnedSize.IndexOf(x, y, z)] = ClipToCell(turned, new Vector3(x, y, z));

            table[facing] = cells;
        }

        return table;
    }

    /// <summary>
    /// The boxes of one cell of a shaped multiblock, from the cell's own block type and state byte
    /// (the facing and the offset in the volume, <see cref="Multiblock.DecodeState"/>), or null
    /// when the structure declares no shape or the state names a cell outside it, which leaves the
    /// caller its full cube.
    /// </summary>
    public static BlockHitbox[]? At(BlockType type, byte state)
    {
        var anchor = type.Renderer == BlockRenderer.Multiblock ? type : BlockType.ById[type.MultiblockAnchorId];
        if (anchor is not { MultiblockCellBoxes: { } table, Multiblock: { } pattern }) return null;

        Multiblock.DecodeState(state, out var facing, out var dx, out var dy, out var dz);
        return pattern.PartAt(facing, dx, dy, dz) == null ? null : table[facing][pattern.SizeAt(facing).IndexOf(dx, dy, dz)];
    }

    private static BlockHitbox[] ClipToCell(BlockHitbox[] boxes, Vector3 cell)
    {
        var pieces = new List<BlockHitbox>();
        foreach (var box in boxes)
        {
            var min = Vector3.Max(box.Min - cell, Vector3.Zero);
            var max = Vector3.Min(box.Max - cell, Vector3.One);
            if (max.X - min.X < MinExtent || max.Y - min.Y < MinExtent || max.Z - min.Z < MinExtent) continue;
            pieces.Add(new BlockHitbox(min, max));
        }

        return [.. pieces];
    }
}
