using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.DryTowers;

/// <summary>
/// Folds a group of dry towers (<see cref="DryTowerSites"/>) into one chunk column inside
/// <see cref="TerrainGenerator.Compute(int, int)"/>, and paints it. The scree slope raises the heightmap itself; the towers
/// and the boulders on it go into the funky terrain's bands (<see cref="FunkyColumns"/>) as sealed rock, so no cave or ore
/// pocket opens in a face. <see cref="Stamp"/> then lays their rock and the scree over what the ores, the cave palette and the
/// strata made of them. Every column is judged alone, so a chunk side never shows. The identity off every group.
/// </summary>
internal static class DryTowerColumns
{
    private const int Count = Chunk.Size * Chunk.Size;

    /// <summary>The chunk column's bands with the towers folded in, or <paramref name="funky"/> unchanged where none stands.
    /// Raises the heights and beds of every column of the slope and closes the cave mouths under it.</summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, int[] bed, int[] waterLevel, float[] entrance,
        FunkyColumns? funky, out DryTowerCells? cells)
    {
        cells = null;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        if (DryTowerSites.Meeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1) is not { } group) return funky;

        int[]? bandBase = null;
        UInt128[]? solid = null;
        bool[]? sealedColumns = null;
        BandCover[]? cover = null;
        var lowest = funky?.LowestBase ?? int.MaxValue;
        for (var i = 0; i < Count; i++)
        {
            var x = worldX0 + (i >> Chunk.SizeShift);
            var z = worldZ0 + (i & Chunk.SizeMask);
            if (waterLevel[i] != TerrainGenerator.NoWater || funky is not null && funky.Solid[i] != UInt128.Zero) continue;
            var down = group.DownSlope(x + 0.5f, z + 0.5f, out var distance);
            if (down > DryTowerConfig.BoulderEnd + 0.1f || group.Room(x + 0.5f, z + 0.5f) <= 0f) continue;

            cells ??= new DryTowerCells(group, Count);
            var rise = group.ScreeRise(x + 0.5f, z + 0.5f, down, distance);
            // Past the inner slope a river or a lake may run: the slope is gone where its bank begins
            if (down > DryTowerConfig.InnerSlope && rise > 0f)
                rise *= 1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.WaterBodyThreshold, TerrainGenerator.SurfaceWaterWeight(x, z));
            heights[i] += (int)MathF.Round(rise);
            bed[i] = Math.Max(bed[i], heights[i]);
            if (down < 1f) entrance[i] = 0f;
            cells.Cells[i] = DryTowerGroup.IsScree(x, z, down) ? DryTowerCell.Scree : DryTowerCell.Ground;

            var top = group.TowerTop(x, z, out var cracked);
            top = Math.Max(top, heights[i] + (int)MathF.Round(group.BoulderRise(x, z, down)));
            var tall = Math.Min(top - heights[i], 127);
            if (tall <= 0) continue;
            bandBase ??= funky?.Base ?? new int[Count];
            solid ??= funky?.Solid ?? new UInt128[Count];
            sealedColumns ??= funky?.Sealed ?? new bool[Count];
            cover ??= funky?.Cover ?? new BandCover[Count];
            bandBase[i] = heights[i];
            solid[i] = UInt128.MaxValue >> (127 - tall);
            sealedColumns[i] = true;
            cover[i] = BandCover.DryRock;
            lowest = Math.Min(lowest, heights[i]);
            cells.Cells[i] = cracked ? DryTowerCell.Crack : DryTowerCell.Rock;
            heights[i] += tall;
        }
        return solid is null ? funky : new FunkyColumns(bandBase!, solid, lowest, sealedColumns, cover, funky?.Ground);
    }

    /// <summary>Lays the towers' and boulders' rock, from a few cells under their foot up, and the scree's loose cover over
    /// the solid cells of the chunk at world origin (<paramref name="worldX0"/>, <paramref name="lowerBoundY"/>,
    /// <paramref name="worldZ0"/>).</summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int lowerBoundY, int worldZ0)
    {
        if (column.DryTowers is not { } towers || column.MaxHeight < lowerBoundY) return;
        for (var i = 0; i < Count; i++)
        {
            var cell = towers.Cells[i];
            if (cell is DryTowerCell.None or DryTowerCell.Ground) continue;
            var (x, z) = (i >> Chunk.SizeShift, i & Chunk.SizeMask);
            var (wx, wz) = (worldX0 + x, worldZ0 + z);
            var top = column.Heights[i];
            var loose = cell == DryTowerCell.Scree;
            var from = Math.Max(lowerBoundY, (loose ? top : column.Funky!.Base[i]) - DryTowerConfig.ScreeDepth + 1);
            var to = Math.Min(lowerBoundY + Chunk.Size - 1, top);
            if (from > to) continue;
            var (distance, across, debris) = (0f, 0f, 0f);
            if (loose)
            {
                towers.Group.DownSlope(wx + 0.5f, wz + 0.5f, out distance);
                across = towers.Group.AcrossSlope(wx + 0.5f, wz + 0.5f);
                debris = towers.Group.Debris(wx + 0.5f, wz + 0.5f);
            }
            for (var y = from; y <= to; y++)
            {
                var index = Chunk.Idx(x, y - lowerBoundY, z);
                // A cave under the slope stays open
                if (blocks[index] == BlockType.Air || BlockType.IsFluid(blocks[index])) continue;
                blocks[index] = loose ? DryTowerPaint.Scree(towers.Group.Rock, wx, y, wz, distance, across, debris)
                    : DryTowerPaint.Rock(towers.Group.Rock, wx, y, wz, cell == DryTowerCell.Crack);
            }
        }
    }
}
