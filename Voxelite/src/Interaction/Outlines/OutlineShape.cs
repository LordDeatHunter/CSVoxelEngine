using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Interaction.Outlines;

/// <summary>
/// GL-free: what one object's outline is drawn round, local to the cell it is asked for: the boxes of all its cells,
/// outlined as their union (<see cref="HitboxUnionEdges"/>), or the round disc of a big wheel (<see cref="WheelShape"/>),
/// whose boxes are only the strips it is met by. <see cref="WholeBlock.OutlineAt"/> gives a standing object's and
/// <see cref="PlacementPlan.Outline"/> that of one about to be placed, so both look the same.
/// </summary>
/// <param name="Boxes">The object's boxes; empty for a wheel.</param>
/// <param name="WheelAxis">The axis a wheel turns about, or -1 for everything that is no wheel.</param>
/// <param name="WheelHub">From the cell to the wheel's hub cell.</param>
public readonly record struct OutlineShape(BlockHitbox[] Boxes, int WheelAxis, Vector3 WheelHub)
{
    /// <summary>The outline round the union of <paramref name="boxes"/>.</summary>
    public static OutlineShape Of(BlockHitbox[] boxes) => new(boxes, -1, default);

    /// <summary>The outline round the wheel whose hub is <paramref name="hub"/> away, turning about <paramref name="axis"/>.</summary>
    public static OutlineShape OfWheel(int axis, Vector3 hub) => new([], axis, hub);

    /// <summary>Replaces <paramref name="result"/> with the outline's segments, grown by <paramref name="pad"/> in total on
    /// every axis.</summary>
    public void Build(float pad, List<HitboxUnionEdges.Segment> result)
    {
        if (WheelAxis < 0)
        {
            HitboxUnionEdges.Build(Boxes, pad, result);
            return;
        }
        result.Clear();
        foreach (var (from, to) in WheelShape.Rings(WheelAxis, pad * 0.5f))
            result.Add(new HitboxUnionEdges.Segment(WheelHub + from, WheelHub + to));
    }

    /// <summary>Whether <paramref name="other"/> has the same outline, by its boxes' values.</summary>
    public bool Matches(in OutlineShape other) =>
        WheelAxis == other.WheelAxis && WheelHub == other.WheelHub
                                     && System.MemoryExtensions.SequenceEqual<BlockHitbox>(Boxes, other.Boxes);
}
