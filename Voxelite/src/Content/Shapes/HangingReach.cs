using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;

namespace VoxelEngine.Content.Shapes;

/// <summary>
/// How far the chain of a hanging block (the lantern) reaches up into the cell it hangs from. The model's chain ends at
/// its own cell's top, which is where a full block begins; a block whose shape stops short of its cell's bottom (a
/// support beam lying across the cell) leaves a gap, and the chain climbs through it until it meets the shape's lowest
/// face that covers the chain's column. Read from the block above's own boxes (<see cref="BeamShape"/> for the beam, its
/// registered or rotated hitboxes for anything else), never from its id, and from the id and state alone, so the
/// mesher can use the snapshot it already has and every client draws what the server's cells say. GL-free.
/// </summary>
public static class HangingReach
{
    private const float CellTop = 1f;
    private const float Epsilon = 1e-4f;

    /// <summary>The cell-local height, 0 to 1, of the lowest face of the block <paramref name="aboveId"/> with state
    /// <paramref name="aboveState"/> over the middle of its cell: the length of chain that reaches up into it. 0 for a
    /// full block, and for one whose boxes miss the middle of the cell (the chain has nothing to meet).</summary>
    public static float GapAbove(ushort aboveId, byte aboveState)
    {
        if (BlockType.ById[aboveId] is not { } type) return 0f;
        var boxes = type.Renderer == BlockRenderer.Beam
            ? BeamShape.Boxes(BeamShape.AxisOf(aboveState), 0)
            : type.RotatedHitboxes is { } rotated ? rotated[BlockType.ShapeIndex(aboveState, rotated.Length)] : type.Hitboxes;
        var lowest = float.MaxValue;
        foreach (var box in boxes)
            if (box.Min.X <= 0.5f && box.Max.X >= 0.5f && box.Min.Z <= 0.5f && box.Max.Z >= 0.5f)
                lowest = float.Min(lowest, box.Min.Y);
        return lowest == float.MaxValue ? 0f : lowest;
    }

    /// <summary><paramref name="quads"/> with the hanging part of the model (every side quad that reaches the cell's
    /// top, the chain) repeated above it, in stacked copies no taller than the original, until it has climbed
    /// <paramref name="gap"/>. The copy's last piece is cut short with its texture cut to match.</summary>
    public static BakedQuad[] ExtendChain(BakedQuad[] quads, float gap)
    {
        var result = new List<BakedQuad>(quads);
        foreach (var quad in quads)
        {
            if (quad.Face >= 4) continue;
            float low = float.MaxValue, high = float.MinValue;
            foreach (var p in quad.Positions) (low, high) = (float.Min(low, p.Y), float.Max(high, p.Y));
            if (high < CellTop - Epsilon || high - low < Epsilon) continue;
            for (var bottom = CellTop; bottom < CellTop + gap - Epsilon; bottom += high - low)
                result.Add(Piece(quad, low, high, bottom, float.Min(high - low, CellTop + gap - bottom)));
        }
        return [.. result];
    }

    // The quad moved so its bottom edge sits at y = bottom and cut to height: its lower corners climb to meet the cut, and
    // take the texture coordinate that far down from their upper neighbor
    private static BakedQuad Piece(BakedQuad quad, float low, float high, float bottom, float height)
    {
        var share = height / (high - low);
        var positions = new Vector3[4];
        var uvs = new Vector2[4];
        for (var j = 0; j < 4; j++)
        {
            var p = quad.Positions[j];
            var isTop = p.Y > (low + high) * 0.5f;
            positions[j] = p with { Y = isTop ? bottom + height : bottom };
            uvs[j] = quad.Uvs[j];
            if (isTop) continue;
            for (var i = 0; i < 4; i++)
            {
                var q = quad.Positions[i];
                if (q.Y > (low + high) * 0.5f && q.X == p.X && q.Z == p.Z)
                    uvs[j] = quad.Uvs[i] + (quad.Uvs[j] - quad.Uvs[i]) * share;
            }
        }
        return quad with { Positions = positions, Uvs = uvs };
    }
}
