using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// The model of a long multiblock (<see cref="MultiblockPattern.IsLong"/>) cut up per cell and turned to every facing, so
/// each cell of the structure meshes its own piece, in its own chunk and lit by its own light. The model is authored whole
/// like any other structure's, with no element crossing from one cell into the next. Built once at the bake; GL-free.
/// </summary>
public static class MultiblockSlices
{
    private const float Slack = 1e-3f;

    /// <summary>The pieces of <paramref name="model"/> by facing and then by <see cref="VolumeSize.IndexOf"/> in the volume
    /// turned to it. Throws an <see cref="InvalidOperationException"/> for a face that crosses a cell's edge or lies in a
    /// cell that is none of the structure's.</summary>
    internal static BakedModel[][] Cut(BakedModel model, MultiblockPattern pattern)
    {
        var table = new BakedModel[4][];
        for (var facing = 0; facing < table.Length; facing++)
        {
            var size = pattern.SizeAt(facing);
            var pieces = new List<BakedQuad>[size.Count];
            for (var i = 0; i < pieces.Length; i++) pieces[i] = [];
            foreach (var quad in MultiblockShape.Rotate(model, facing, pattern.Size).Quads)
            {
                var cell = CellOf(quad, size);
                var (x, y, z) = ((int)cell.X, (int)cell.Y, (int)cell.Z);
                if (pattern.PartAt(facing, x, y, z) == null)
                    throw new InvalidOperationException(
                        $"The model of multiblock '{pattern.Anchor.Name}' has a face at {quad.Positions[0]} in a cell that is none of the structure's.");
                pieces[size.IndexOf(x, y, z)].Add(quad with
                {
                    Positions = Array.ConvertAll(quad.Positions, position =>
                    {
                        var local = position - cell;
                        if (Vector3.Clamp(local, new Vector3(-Slack), new Vector3(1f + Slack)) != local)
                            throw new InvalidOperationException(
                                $"The model of multiblock '{pattern.Anchor.Name}' has a face reaching from the cell at {cell} to {position}; an element of a long structure ends at its cell's edge.");
                        return local;
                    }),
                });
            }
            table[facing] = Array.ConvertAll(pieces, quads => model with { Quads = [.. quads] });
        }
        return table;
    }

    /// <summary>The piece the cell of <paramref name="anchor"/>'s structure with that state byte draws, or null for a state
    /// that names none of its cells.</summary>
    internal static BakedModel? At(BlockType anchor, byte state)
    {
        var pattern = anchor.Multiblock!;
        var (facing, x, y, z) = pattern.OffsetOf(state);
        return pattern.PartAt(facing, x, y, z) == null ? null : anchor.MultiblockCellModels![facing][pattern.SizeAt(facing).IndexOf(x, y, z)];
    }

    // The cell a face belongs to: the one just behind it, so a face on a cell's edge goes with its own element
    private static Vector3 CellOf(BakedQuad quad, VolumeSize size)
    {
        var center = Vector3.Zero;
        foreach (var position in quad.Positions) center += position / quad.Positions.Length;
        center -= quad.Normal * (2f * Slack);
        return Vector3.Clamp(center.Floor(), Vector3.Zero, size.Extent - Vector3.One);
    }
}
