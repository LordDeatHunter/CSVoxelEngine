using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Hell.BasaltRuins;

/// <summary>
/// The cells of a basalt ruin (<see cref="BasaltRuinSite"/>): its room layout's cells as the collapse leaves them
/// (<see cref="BasaltRuinDecay"/>), over a basalt foundation that fills each ground floor column down through open cavern
/// (air or a pool) to the first solid cell, at most <see cref="WorldFeatureConfig.BasaltRuinFoundationDepth"/> rows. One cell
/// function, <see cref="CellAt"/>, feeds both the chunk stamp and the point query, so they agree across every chunk seam.
/// Every cell stays inside its layer. GL-free and pure.
/// </summary>
public static class BasaltRuinGenerator
{
    private static readonly ushort Basalt = ContentRegistry.RequireBlock("basalt").Id;

    /// <summary>The cell the ruin over hell column (x, z) of <paramref name="layer"/> writes at world (x, y, z):
    /// <see cref="StructureCell.None"/> when none does, else a packed <see cref="StructureCell"/>.</summary>
    public static int CellAt(int x, int y, int z, int layer) =>
        BasaltRuinPlacement.SiteCovering(x, z, layer) is { } site ? CellAt(site, x, y, z, new Dictionary<long, float>())
            : StructureCell.None;

    /// <summary>The cell <paramref name="site"/> writes at world (x, y, z), reading the cavern field through
    /// <paramref name="samples"/>.</summary>
    public static int CellAt(BasaltRuinSite site, int x, int y, int z, Dictionary<long, float> samples)
    {
        if (y < site.BottomY || y > site.TopY) return StructureCell.None;
        return y >= site.FloorY ? CellOf(site, x, y, z, 0) : CellOf(site, x, y, z, FoundationRows(site, x, z, samples));
    }

    // The cell for a column whose foundation is known to be foundationRows deep
    private static int CellOf(BasaltRuinSite site, int x, int y, int z, int foundationRows)
    {
        var ly = y - site.FloorY;
        if (ly >= 0) return BasaltRuinDecay.CellAt(site, x - site.CenterX, ly, z - site.CenterZ);
        return -ly <= foundationRows ? StructureCell.Pack(Basalt, 0) : StructureCell.None;
    }

    /// <summary>How many rows of foundation column (x, z) takes under the floor: under a ground floor room, the open cells
    /// running down from the floor to the first solid one, at most the foundation depth and never out of the layer.</summary>
    internal static int FoundationRows(BasaltRuinSite site, int x, int z, Dictionary<long, float> samples)
    {
        if (site.Layout.RoomAt(0, x - site.CenterX, z - site.CenterZ) == null) return 0;
        var rows = 0;
        while (site.FloorY - rows - 1 >= site.BottomY && HellGenerator.IsOpen(x, site.FloorY - rows - 1, z, samples)) rows++;
        return rows;
    }

    /// <summary>Writes the part of <paramref name="site"/> inside the chunk whose minimum corner is (worldX0, worldY0,
    /// worldZ0), assigning each written cell's state (the block id decides what it means).</summary>
    public static void StampSite(BasaltRuinSite site, ushort[] blocks, ref byte[]? state, int worldX0, int worldY0,
        int worldZ0)
    {
        var samples = new Dictionary<long, float>();
        var xLo = Math.Max(site.MinX, worldX0);
        var xHi = Math.Min(site.MaxX, worldX0 + Chunk.Size - 1);
        var zLo = Math.Max(site.MinZ, worldZ0);
        var zHi = Math.Min(site.MaxZ, worldZ0 + Chunk.Size - 1);
        var yLo = Math.Max(site.BottomY, worldY0);
        var yHi = Math.Min(site.TopY, worldY0 + Chunk.Size - 1);
        for (var x = xLo; x <= xHi; x++)
        for (var z = zLo; z <= zHi; z++)
        {
            var foundation = yLo < site.FloorY ? FoundationRows(site, x, z, samples) : 0;
            for (var y = yLo; y <= yHi; y++)
                Write(blocks, ref state, x - worldX0, y - worldY0, z - worldZ0, CellOf(site, x, y, z, foundation));
        }
    }

    private static void Write(ushort[] blocks, ref byte[]? state, int x, int y, int z, int cell)
    {
        if (cell < 0) return;
        var index = Chunk.Idx(x, y, z);
        blocks[index] = StructureCell.BlockOf(cell);
        var cellState = StructureCell.StateOf(cell);
        if (cellState != 0 || state != null)
            (state ??= new byte[Chunk.Size * Chunk.Size * Chunk.Size])[index] = cellState;
    }
}
