using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.WorldGen.Mires;

/// <summary>
/// The shape of a pit inside one chunk column, whatever ground it lies in (<see cref="MirePits"/>, the underground jungle's):
/// a lobed patch grown from its middle over the columns that can hold mire, then sunk a block deeper with every ring inward.
/// Arrays are indexed like <see cref="ColumnData.Heights"/>.
/// </summary>
internal static class MirePatch
{
    private const int JitterSalt = 0x3A1F;

    /// <summary>The columns inside the outline that <paramref name="canHold"/> mire, joined to the middle one
    /// (<paramref name="mx"/>, <paramref name="mz"/>) and marked 1; null when they are too few or too little of their rim is
    /// level with them (<paramref name="heightAt"/> against <paramref name="level"/>).</summary>
    internal static byte[]? Grow(int x0, int z0, int mx, int mz, int level, float radius, LobedOutline outline,
        Func<int, int, bool> canHold, Func<int, int, int> heightAt)
    {
        var depths = new byte[Chunk.Size * Chunk.Size];
        if (!canHold(mx, mz)) return null;
        var open = new Stack<(int X, int Z)>();
        depths[VoxelCoords.ColumnIndex(mx, mz)] = 1;
        open.Push((mx, mz));
        var count = 0;
        while (open.TryPop(out var at))
        {
            count++;
            foreach (var (x, z) in ((int, int)[])[(at.X + 1, at.Z), (at.X - 1, at.Z), (at.X, at.Z + 1), (at.X, at.Z - 1)])
            {
                var (dx, dz) = (x - mx, z - mz);
                var edge = radius * outline.Factor(dx, dz) + MirePitConfig.RimJitter * LobedOutline.Jitter(x0 + x, z0 + z, JitterSalt);
                if (dx * dx + dz * dz > edge * edge || !canHold(x, z)) continue;
                ref var depth = ref depths[VoxelCoords.ColumnIndex(x, z)];
                if (depth > 0) continue;
                depth = 1;
                open.Push((x, z));
            }
        }
        if (count < MirePitConfig.MinColumns) return null;

        var (rim, even) = (0, 0);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            if (depths[VoxelCoords.ColumnIndex(x, z)] > 0 || !MirePit.Touches(depths, x, z)) continue;
            rim++;
            if (heightAt(x, z) == level) even++;
        }
        return even >= rim * MirePitConfig.LevelRimShare ? depths : null;
    }

    /// <summary>Lowers the patch block by block from its edge inward, from <paramref name="min"/> blocks at its rim and never
    /// past <paramref name="deepest"/>; returns the depth it reached.</summary>
    internal static int Deepen(byte[] depths, int min, int deepest)
    {
        for (var i = 0; i < depths.Length; i++)
            if (depths[i] > 0) depths[i] = (byte)min;
        var reached = min;
        for (var depth = min; depth < deepest; depth++)
        {
            var lower = (byte[])depths.Clone();
            for (var x = 1; x < Chunk.SizeMask; x++)
            for (var z = 1; z < Chunk.SizeMask; z++)
            {
                var i = VoxelCoords.ColumnIndex(x, z);
                if (depths[i] != depth || depths[VoxelCoords.ColumnIndex(x + 1, z)] < depth
                    || depths[VoxelCoords.ColumnIndex(x - 1, z)] < depth || depths[VoxelCoords.ColumnIndex(x, z + 1)] < depth
                    || depths[VoxelCoords.ColumnIndex(x, z - 1)] < depth) continue;
                lower[i] = (byte)(depth + 1);
                reached = depth + 1;
            }
            lower.CopyTo(depths, 0);
        }
        return reached;
    }
}
