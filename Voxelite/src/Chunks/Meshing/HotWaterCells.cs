using System;
using VoxelEngine.Simulation.Fluids;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The mesher's view of the cells <see cref="HotWater"/> reads, in chunk-local coordinates: the padded snapshot for every
/// cell it holds (the chunk and its one-cell border), and under that, down the chunk's own columns, the heaters of the
/// chunk below (<see cref="FillBelow"/>), so a water top a heater warms from deeper than the border steams exactly as the
/// live rule (<see cref="ChunkManager.IsHotWater"/>) says. Built on the mesh threads from the resolved neighbors.
/// </summary>
internal readonly struct HotWaterCells(ushort[] padded, ushort[] heatersBelow, bool anyBelow) : IFluidCellReader
{
    /// <summary>
    /// Fills <paramref name="heatersBelow"/> (a chunk's worth of cells, indexed like <paramref name="below"/>) with the
    /// <c>heatsWater</c> blocks of <paramref name="below"/> whose heat climbs past its top row into the chunk over it,
    /// air everywhere else; false (and nothing written) when none does, which most chunks answer from their palette.
    /// </summary>
    internal static bool FillBelow(ChunkBlocks? below, ushort[] heatersBelow)
    {
        var reach = BlockType.MaxHeatsWaterReach;
        if (below is null || reach < 2) return false;
        var any = false;
        foreach (var id in below.IdSpan)
            any |= BlockType.HeatsWaterReachOf(id) > 0;
        if (!any) return false;

        Array.Clear(heatersBelow);
        any = false;
        // The top row is in the padded snapshot already; only the rows a heater's reach can lift over it count
        for (var y = Math.Max(0, Size - reach); y < Size - 1; y++)
        for (var x = 0; x < Size; x++)
        for (var z = 0; z < Size; z++)
        {
            var i = Idx(x, y, z);
            var id = below.Get(i);
            if (y + BlockType.HeatsWaterReachOf(id) < Size) continue;
            heatersBelow[i] = id;
            any = true;
        }
        return any;
    }

    public bool TryGetCell(int x, int y, int z, out ushort id, out byte state)
    {
        state = 0;
        if (y >= -1)
        {
            id = padded[VoxelEmitter.PaddedIndex(x, y, z)];
            return true;
        }
        id = anyBelow && (uint)x < Size && (uint)z < Size && y >= -Size ? heatersBelow[Idx(x, y + Size, z)] : BlockType.Air;
        return true;
    }
}
