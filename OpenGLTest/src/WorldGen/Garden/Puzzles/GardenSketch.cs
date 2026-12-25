using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>A garden's furniture while it is laid out: the cells written so far. Used by one thread and thrown away.</summary>
internal sealed class GardenSketch(GardenSite site)
{
    internal GardenSite Site => site;
    internal GardenLayout Layout => site.Layout;

    internal Dictionary<GardenCell, int> Cells { get; } = [];

    /// <summary>Whether something was written to the cell, open air included.</summary>
    internal bool IsTaken(GardenCell cell) => Cells.ContainsKey(cell);

    /// <summary>The block written to the cell; air where nothing was.</summary>
    internal ushort BlockAt(GardenCell cell) =>
        Cells.TryGetValue(cell, out var packed) ? StructureCell.BlockOf(packed) : BlockType.Air;

    /// <summary>Writes <paramref name="block"/>, its front along the local (<paramref name="du"/>, <paramref name="dv"/>) if
    /// it has one, or state 0.</summary>
    internal void Put(GardenCell cell, ushort block, int du = 0, int dv = 1) =>
        Cells[cell] = GardenDressing.Turned(site, block, du, dv);

    /// <summary>Writes <paramref name="block"/> with its <paramref name="state"/> byte as given.</summary>
    internal void PutState(GardenCell cell, ushort block, byte state) => Cells[cell] = StructureCell.Pack(block, state);

    /// <summary>Keeps the cell open air, whatever the dressing would put there.</summary>
    internal void Clear(GardenCell cell) => Cells[cell] = BlockType.Air;

    /// <summary>The cells of <paramref name="blocks"/> that stand on the floor whose turf is the row
    /// <paramref name="floorY"/>.</summary>
    internal IEnumerable<GardenCell> Standing(ushort[] blocks, int floorY)
    {
        foreach (var (cell, packed) in Cells)
            if (cell.Y == floorY + 1 && Array.IndexOf(blocks, StructureCell.BlockOf(packed)) >= 0) yield return cell;
    }
}
