using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction.Outlines;

namespace VoxelEngine.Interaction.Planning;

/// <summary>
/// GL-free: everything one placement would write, worked out before anything is (<see cref="PlacementPlanner"/>). The
/// placement writes exactly these cells and the preview outlines exactly these, so what is shown is what is placed.
/// </summary>
/// <param name="Cells">The cells, the block's own (its lower or main half, a wheel's hub) first.</param>
/// <param name="Fits">Whether every one of them may be written; a plan that does not fit still says where it would go.</param>
/// <param name="Refusal">What the player is told when it does not fit, or null for nothing.</param>
public sealed record PlacementPlan(IReadOnlyList<PlannedCell> Cells, bool Fits, string? Refusal = null)
{
    /// <summary>The block's own cell.</summary>
    public PlannedCell Main => Cells[0];

    /// <summary>Whether placing a block fills more cells than its own: a door, a workbench, a big wheel, a utility pole. Read from the
    /// block's data, so a new kind of block with more cells is previewed without being named.</summary>
    public static bool FillsSeveralCells(BlockType? type) =>
        type is { RaisesIds.Length: > 0 } or { UpperHalfId: not 0 } or { SideHalfId: not 0 } or { WheelRimId: not 0 };

    /// <summary>The outline round the whole object, local to <see cref="Main"/>'s cell.</summary>
    public OutlineShape Outline()
    {
        if (BlockType.ById[Main.Id] is { WheelRimId: not 0 })
            return OutlineShape.OfWheel(WheelShape.AxisOf(Main.Id, Main.State), Vector3.Zero);
        List<BlockHitbox> boxes = [];
        foreach (var (cell, id, state) in Cells)
        foreach (var box in BlockShape.BoxesOf(id, state))
            boxes.Add(new BlockHitbox(box.Min + cell - Main.Cell, box.Max + cell - Main.Cell));
        return OutlineShape.Of([.. boxes]);
    }
}
