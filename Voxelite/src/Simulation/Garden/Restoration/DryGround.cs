using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Simulation.Garden.Restoration;

/// <summary>The dry floor nearest to a cell of water: where a restored thing goes.</summary>
internal static class DryGround
{
    // A step up or down counts as this many blocks sideways, so the floor before a pool wins over its rim
    private const float RowCost = 1.5f;

    /// <summary>The point to stand on nearest to the <paramref name="water"/> cell: two open cells over a solid one, within
    /// <see cref="GardenPlayConfig.DryGroundReach"/>. False where there is none.</summary>
    internal static bool TryFind(ChunkManager chunks, (int X, int Y, int Z) water, out Vector3 feet)
    {
        const int reach = GardenPlayConfig.DryGroundReach;
        const int rows = GardenPlayConfig.DryGroundRows;
        feet = default;
        var best = float.MaxValue;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        for (var dy = -rows; dy <= rows; dy++)
        {
            var cost = MathF.Sqrt(dx * dx + dz * dz) + RowCost * Math.Abs(dy);
            if (cost >= best || !IsStandable(chunks, water.X + dx, water.Y + dy, water.Z + dz)) continue;
            best = cost;
            feet = new Vector3(water.X + dx + 0.5f, water.Y + dy, water.Z + dz + 0.5f);
        }
        return best < float.MaxValue;
    }

    /// <summary>Whether the two cells over the <paramref name="water"/> cell are open air: a flyer can come up there.</summary>
    internal static bool IsClearOver(ChunkManager chunks, (int X, int Y, int Z) water) =>
        IsOpen(chunks, water.X, water.Y + 1, water.Z) && IsOpen(chunks, water.X, water.Y + 2, water.Z);

    private static bool IsStandable(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y - 1, z, out var ground, out _) && BlockType.IsSolid(ground)
        && IsOpen(chunks, x, y, z) && IsOpen(chunks, x, y + 1, z);

    private static bool IsOpen(ChunkManager chunks, int x, int y, int z) =>
        chunks.TryGetCell(x, y, z, out var id, out _) && !BlockType.IsSolid(id) && !BlockType.IsFluid(id);
}
