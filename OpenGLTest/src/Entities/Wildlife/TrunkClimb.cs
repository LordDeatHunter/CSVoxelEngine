using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.Entities.Wildlife;

/// <summary>
/// A climb up a tree trunk, the reusable part of every trunk climber (the squirrel): which trunk to make for
/// (<see cref="FindTrunk"/>), where a body clings to it (<see cref="ClingPoint"/>) and how far up it may go
/// (<see cref="CanRise"/>). GL-free rules over the live cells.
/// </summary>
public static class TrunkClimb
{
    /// <summary>
    /// The foot of the nearest tree trunk within <see cref="WildlifeConfig.TrunkSearchBlocks"/> of
    /// <paramref name="from"/> (and two cells up or down): a tree wood cell with
    /// <see cref="WildlifeConfig.TrunkMinHeightBlocks"/> of wood stacked from it and no wood under it. Null when no
    /// tree stands there.
    /// </summary>
    public static (int X, int Y, int Z)? FindTrunk(ChunkManager chunks, Vector3 from)
    {
        var range = WildlifeConfig.TrunkSearchBlocks;
        var (cx, cy, cz) = from.BlockCell();
        (int X, int Y, int Z)? best = null;
        var bestSquared = float.PositiveInfinity;
        for (var z = cz - range; z <= cz + range; z++)
        for (var x = cx - range; x <= cx + range; x++)
        for (var y = cy - 2; y <= cy + 2; y++)
        {
            if (!IsWood(chunks, x, y, z) || IsWood(chunks, x, y - 1, z)) continue;
            var tall = true;
            for (var up = 1; up < WildlifeConfig.TrunkMinHeightBlocks && tall; up++) tall = IsWood(chunks, x, y + up, z);
            if (!tall) continue;
            var squared = Vector2.DistanceSquared(new Vector2(from.X, from.Z), new Vector2(x + 0.5f, z + 0.5f));
            if (squared >= bestSquared) continue;
            bestSquared = squared;
            best = (x, y, z);
        }
        return best;
    }

    /// <summary>The side of trunk column (<paramref name="trunkX"/>, <paramref name="trunkZ"/>) a body at
    /// <paramref name="position"/> is on: the unit axis from the trunk toward it.</summary>
    public static Vector3 SideOf(int trunkX, int trunkZ, Vector3 position)
    {
        var dx = position.X - (trunkX + 0.5f);
        var dz = position.Z - (trunkZ + 0.5f);
        return MathF.Abs(dx) >= MathF.Abs(dz) ? new Vector3(MathF.Sign(dx) == 0 ? 1 : MathF.Sign(dx), 0f, 0f)
            : new Vector3(0f, 0f, MathF.Sign(dz));
    }

    /// <summary>How far the bark of the wood cell (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>)
    /// stands off its column's axis: half a block for a full trunk, less for a thin one (its drawn width,
    /// <see cref="TreeWoodShape.HalfWidth"/>); half a block too where no wood is.</summary>
    public static float BarkHalfWidth(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out var state) && BlockType.IsTreeWood(id)
            ? TreeWoodShape.HalfWidth(WoodState.Thickness(state))
            : 0.5f;

    /// <summary>Where a body <paramref name="halfWidth"/> wide clings to that trunk column on its
    /// <paramref name="side"/> at height <paramref name="y"/>: flat against bark <paramref name="bark"/> off the
    /// axis (<see cref="BarkHalfWidth"/>).</summary>
    public static Vector3 ClingPoint(int trunkX, int trunkZ, Vector3 side, float bark, float halfWidth, float y) =>
        new Vector3(trunkX + 0.5f, y, trunkZ + 0.5f) + side * (bark + halfWidth + WildlifeConfig.TrunkClingGapBlocks);

    /// <summary>Whether the trunk still carries a body clinging at <paramref name="point"/> on its
    /// <paramref name="side"/>: the cell behind it is tree wood.</summary>
    public static bool Holds(ChunkManager chunks, int trunkX, int trunkZ, Vector3 point) =>
        IsWood(chunks, trunkX, MathUtils.FloorToInt(point.Y), trunkZ);

    /// <summary>Whether a body clinging at <paramref name="point"/>, <paramref name="halfHeight"/> to its top, can
    /// go <paramref name="step"/> higher: the trunk goes on beside it and nothing solid is in its way.</summary>
    public static bool CanRise(ChunkManager chunks, int trunkX, int trunkZ, Vector3 point, float halfHeight, float step)
    {
        var top = point.Y + halfHeight + step;
        if (!IsWood(chunks, trunkX, MathUtils.FloorToInt(top), trunkZ)) return false;
        var (x, y, z) = new Vector3(point.X, top, point.Z).BlockCell();
        return !BlockType.IsSolid(chunks.GetBlockGlobal(x, y, z));
    }

    /// <summary>Whether solid ground lies right under a body clinging at <paramref name="point"/>,
    /// <paramref name="halfHeight"/> down to its feet: the climb down is over.</summary>
    public static bool AtFoot(ChunkManager chunks, Vector3 point, float halfHeight)
    {
        var (x, y, z) = new Vector3(point.X, point.Y - halfHeight - 0.05f, point.Z).BlockCell();
        return BlockType.IsSolid(chunks.GetBlockGlobal(x, y, z));
    }

    private static bool IsWood(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsTreeWood(id);
}
