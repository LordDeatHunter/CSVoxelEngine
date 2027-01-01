using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Particles.Crumble;

/// <summary>
/// Which solid boxes a block's drawn geometry is: its hitboxes, when faces are drawn on the outside of each of them, or
/// the one box round the geometry when every face lies on that box's outside (a torch, whose hitbox is only an aim box).
/// What is drawn beyond the boxes (an ore's rocks, a turf's fringe) does not matter. A crossed plant, a slanted or a
/// many-boxed shape is neither. GL-free.
/// </summary>
internal static class PieceSolids
{
    // How far a hitbox may be off the model it traces, in blocks
    private const float Slack = 0.02f;
    // A shape of more boxes than this is not cut box by box: each would be a crumb of its own
    private const int MaxBoxes = 10;
    // A box with this many sides drawn whole is solid: its neighbors hide the others
    private const int DrawnSides = 2;

    /// <summary>Fills <paramref name="solids"/> with the boxes; false, with it empty, when the geometry is no such
    /// shape. <paramref name="bounds"/> is the box round all of it either way.</summary>
    internal static bool TryFind(List<PieceFace> faces, ReadOnlySpan<BlockHitbox> shape, List<BlockHitbox> solids,
        out BlockHitbox bounds)
    {
        solids.Clear();
        bounds = BoundsOf(faces);
        if (AreDrawn(faces, shape))
        {
            solids.AddRange(shape);
            return true;
        }
        if (!IsHull(faces, bounds)) return false;
        solids.Add(bounds);
        return true;
    }

    private static bool AreDrawn(List<PieceFace> faces, ReadOnlySpan<BlockHitbox> shape)
    {
        if (shape.Length is 0 or > MaxBoxes) return false;
        foreach (var box in shape)
        {
            var drawn = 0;
            for (var side = 0; side < 6; side++)
            {
                var area = 0f;
                foreach (var face in faces)
                    if (IsOn(face, box, side))
                        area += face.Area;
                if (area > 0.9f * PieceFace.AreaOf(box, side)) drawn++;
            }
            if (drawn < DrawnSides) return false;
        }
        return true;
    }

    private static bool IsHull(List<PieceFace> faces, in BlockHitbox bounds)
    {
        if (bounds.Size.X < Slack || bounds.Size.Y < Slack || bounds.Size.Z < Slack) return false;
        foreach (var face in faces)
            if (face.Side < 0 || !IsOn(face, bounds, face.Side)) return false;
        return true;
    }

    private static bool IsOn(in PieceFace face, in BlockHitbox box, int side) =>
        face.Side == side && MathF.Abs(face.Plane - PieceFace.PlaneOf(box, side)) < Slack && face.LiesIn(box);

    private static BlockHitbox BoundsOf(List<PieceFace> faces)
    {
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (var face in faces)
            for (var i = 0; i < face.Count; i++)
            {
                min = Vector3.Min(min, face[i].Position);
                max = Vector3.Max(max, face[i].Position);
            }
        return new BlockHitbox(min, max);
    }
}
