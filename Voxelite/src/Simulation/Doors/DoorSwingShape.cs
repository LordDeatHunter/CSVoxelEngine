using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Interaction;

namespace VoxelEngine.Simulation.Doors;

/// <summary>
/// GL-free geometry of a side-hinged door's swing. The shut panel (the block's closed boxes, authored facing north)
/// turns a quarter turn about a vertical pin through the middle of its hinge-side end, which carries it exactly onto
/// the open boxes; <see cref="PanelMatrix"/> is that turn at any point of the swing, placed in the world, which the draw
/// (<c>DoorPasses</c>) is built on.
/// </summary>
public static class DoorSwingShape
{
    /// <summary>The bounds of the shut panel of <paramref name="type"/> in its authored cell (facing north, hinged
    /// left), which a right-hand hinge shares: the mirror of a panel spanning the cell is the same box.</summary>
    public static (Vector3 Min, Vector3 Max) ClosedBounds(BlockType type) =>
        (type.Hitboxes.Select(b => b.Min).Aggregate(Vector3.Min), type.Hitboxes.Select(b => b.Max).Aggregate(Vector3.Max));

    /// <summary>
    /// The transform from the authored shut panel (cell-local, facing north; the mirrored model for a right-hand
    /// hinge) to the world, for a door in <paramref name="cell"/> swinging to <paramref name="state"/> and standing
    /// <paramref name="open"/> (0 shut to 1 open) of the way.
    /// </summary>
    public static Matrix4x4 PanelMatrix(BlockType type, Vector3 cell, byte state, float open)
    {
        var (min, max) = ClosedBounds(type);
        var halfThickness = (max.Z - min.Z) * 0.5f;
        var hingeRight = DoorState.HingeRight(state);
        // The pin stands half a panel thickness in from the hinge-side end, so the turned panel stays in the cell
        var pin = new Vector3(hingeRight ? max.X - halfThickness : min.X + halfThickness, 0f, (min.Z + max.Z) * 0.5f);
        var swing = (hingeRight ? -1f : 1f) * open * MathF.PI * 0.5f;
        var center = new Vector3(0.5f, 0f, 0.5f);
        return Matrix4x4.CreateTranslation(-pin) * Matrix4x4.CreateRotationY(swing) * Matrix4x4.CreateTranslation(pin)
               * Matrix4x4.CreateTranslation(-center) * Matrix4x4.CreateRotationY(FacingAngle(DoorState.Facing(state)))
               * Matrix4x4.CreateTranslation(center + cell);
    }

    // The turn about the cell's middle that HorizontalFacing.RotatePoint makes for each facing
    private static float FacingAngle(int facing) => facing switch
    {
        1 => MathF.PI,
        2 => MathF.PI * 0.5f,
        3 => -MathF.PI * 0.5f,
        _ => 0f,
    };

    /// <summary>The world box, two cells tall, the panel of <paramref name="swing"/> fills once it has arrived.</summary>
    public static (Vector3 Min, Vector3 Max) RestingBox(in DoorSwing swing)
    {
        var shapes = BlockType.ById[swing.LowerId]!.RotatedHitboxes!;
        var boxes = shapes[BlockType.ShapeIndex(swing.State, shapes.Length)];
        return (swing.Cell + boxes.Select(b => b.Min).Aggregate(Vector3.Min),
            swing.Cell + boxes.Select(b => b.Max).Aggregate(Vector3.Max) + Vector3.UnitY);
    }
}
