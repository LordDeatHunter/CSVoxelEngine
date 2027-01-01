using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Entities.Wildlife.Perching;

/// <summary>The top of a solid block as it is drawn: a thin branch's on its center line, a whole block's anywhere a little in
/// from its edges. Gone once the block is, or once a branch grew thicker.</summary>
internal sealed record BlockFoothold((int X, int Y, int Z) Cell, ushort Id, Vector3 Point) : Foothold(Point)
{
    // How far under the feet the block that carries them is looked for (a sweep stops a step short of it)
    private const float FeetSlack = BoxSweep.StepSize + 0.01f;

    // How far up or down the feet move to one they came down beside
    private const float MaxStepBlocks = 0.35f;

    // How far in from a whole block's edge the feet stand
    private const float EdgeInset = 0.2f;

    /// <inheritdoc />
    public override bool Holds(ChunkManager chunks)
    {
        if (chunks.GetBlockGlobal(Cell.X, Cell.Y, Cell.Z) != Id) return false;
        return !BlockType.IsTreeWood(Id) || Point.Y == Cell.Y + WoodTop(chunks.GetStateGlobal(Cell.X, Cell.Y, Cell.Z));
    }

    /// <summary>The foothold on the block at a cell nearest to <paramref name="near"/> (only its X and Z are read), or null
    /// where there is nothing solid or no room over it for a body of <paramref name="halfExtents"/>.</summary>
    public static BlockFoothold? On(ChunkManager chunks, (int X, int Y, int Z) cell, Vector3 near, Vector3 halfExtents)
    {
        var (x, y, z) = cell;
        var id = chunks.GetBlockGlobal(x, y, z);
        if (!BlockType.IsSolid(id)) return null;
        var thin = IsThinWood(chunks, id, x, y, z);
        var local = thin
            ? new Vector2(0.5f)
            : new Vector2(Math.Clamp(near.X - x, EdgeInset, 1f - EdgeInset), Math.Clamp(near.Z - z, EdgeInset, 1f - EdgeInset));
        if (TopAt(chunks, id, x, y, z, local) is not { } top) return null;
        var point = new Vector3(x + local.X, y + top, z + local.Y);
        return BoxSweep.IsColliding(point + new Vector3(0f, halfExtents.Y + 0.01f, 0f), halfExtents, chunks)
            ? null
            : new BlockFoothold(cell, id, point);
    }

    /// <summary>
    /// The nearest foothold for a body that came to rest with its center at <paramref name="center"/> on the edge of
    /// something: a limb its box caught, a ledge its feet are past. Null when its feet stand well already, or when nothing
    /// under it has room.
    /// </summary>
    public static BlockFoothold? Beside(ChunkManager chunks, Vector3 center, Vector3 halfExtents)
    {
        var feet = center - new Vector3(0f, halfExtents.Y, 0f);
        var (x, y, z) = (feet - new Vector3(0f, FeetSlack, 0f)).BlockCell();
        var under = chunks.GetBlockGlobal(x, y, z);
        if (BlockType.IsSolid(under) && !IsThinWood(chunks, under, x, y, z)
            && TopAt(chunks, under, x, y, z, new Vector2(feet.X - x, feet.Z - z)) is { } top
            && MathF.Abs(y + top - feet.Y) <= FeetSlack * 2f)
            return null;

        BlockFoothold? best = null;
        var bestDistance = float.PositiveInfinity;
        for (var cx = MathUtils.FloorToInt(feet.X - halfExtents.X); cx <= MathUtils.FloorToInt(feet.X + halfExtents.X); cx++)
        for (var cz = MathUtils.FloorToInt(feet.Z - halfExtents.Z); cz <= MathUtils.FloorToInt(feet.Z + halfExtents.Z); cz++)
        {
            if (On(chunks, (cx, y, cz), feet, halfExtents) is not { } spot) continue;
            var distance = Vector3.DistanceSquared(spot.Point, feet);
            if (distance >= bestDistance || MathF.Abs(spot.Point.Y - feet.Y) > MaxStepBlocks) continue;
            bestDistance = distance;
            best = spot;
        }
        return best;
    }

    private static bool IsThinWood(ChunkManager chunks, ushort id, int x, int y, int z) =>
        BlockType.IsTreeWood(id) && TreeWoodShape.IsThin(chunks.GetStateGlobal(x, y, z));

    // The top of a branch's node, which its tubes never pass, or of a whole log
    private static float WoodTop(byte state) =>
        TreeWoodShape.IsThin(state) ? 0.5f + TreeWoodShape.HalfWidth(WoodState.Thickness(state)) : 1f;

    // How high the block is at a point of its cell; what collides whole is as high as its cell
    private static float? TopAt(ChunkManager chunks, ushort id, int x, int y, int z, Vector2 local)
    {
        if (BlockType.IsTreeWood(id)) return WoodTop(chunks.GetStateGlobal(x, y, z));
        if (!BlockType.CollidesByHitboxOf(id)) return 1f;
        float? top = null;
        foreach (var box in BlockShape.BoxesAt(id, chunks, x, y, z))
            if (local.X >= box.Min.X && local.X <= box.Max.X && local.Y >= box.Min.Z && local.Y <= box.Max.Z)
                top = MathF.Max(top ?? 0f, box.Max.Y);
        return top;
    }
}
