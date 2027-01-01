using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Anomalies;

/// <summary>
/// A desert sinkhole's sandstone (<see cref="SinkholeCut.Desert"/>): every plain stone cell of a column inside the shaft or
/// within <see cref="AnomalyConfig.SinkholeShellThickness"/> of its wall (<see cref="SinkholeCut.InShell"/>), from the
/// column's top down to <see cref="SinkholeCut.ShellBottom"/>, becomes sandstone, so the slumped rim, the ledge, the walls
/// and the floor wear the desert's rock instead of plain stone under the shallow sandstone cover; a loose pocket (gravel,
/// sand) under the column's soil is firmed to sandstone too, so none hangs over the shaft. Runs after the cave
/// palette and before <see cref="Caves.BiomeStone"/> and the arid strata, which then find no plain stone there. Material
/// only: air, fluids, ores, the soil and
/// every other block keep theirs. A pure function of the site and the chunk's own cells.
/// </summary>
internal static class SinkholeStone
{
    [ThreadStatic] private static List<AnomalySite>? _sites;

    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        var sites = _sites ??= new List<AnomalySite>();
        sites.Clear();
        if (!AnomalySites.SitesMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, sites)) return;
        var chunkTop = worldY0 + Chunk.SizeMask;
        foreach (var site in sites)
        {
            if (site.Sinkhole is not { Desert: true } hole || hole.ShellBottom > chunkTop) continue;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                if (!hole.InShell(worldX0 + x, worldZ0 + z)) continue;
                var i = (x << Chunk.SizeShift) | z;
                var height = column.Heights[i];
                var from = Math.Max(hole.ShellBottom, worldY0);
                var to = Math.Min(height, chunkTop);
                // Under the column's own soil a loose pocket (gravel, sand) is firmed too, so none hangs over the shaft
                var soilBottom = height - column.DirtDepth[i];
                for (var wy = from; wy <= to; wy++)
                {
                    var idx = Chunk.Idx(x, wy - worldY0, z);
                    var block = blocks[idx];
                    if (block == TerrainGenerator.RockBlock || wy <= soilBottom && BlockType.IsFalling(block))
                        blocks[idx] = TerrainGenerator.SandstoneBlock;
                }
            }
        }
    }
}
