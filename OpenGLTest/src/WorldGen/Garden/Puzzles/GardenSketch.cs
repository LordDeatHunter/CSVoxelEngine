using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden.Statues;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>A garden's furniture while it is laid out: the cells written so far. Used by one thread and thrown away.</summary>
internal sealed class GardenSketch(GardenSite site)
{
    internal GardenSite Site => site;
    internal GardenLayout Layout => site.Layout;

    internal Dictionary<GardenCell, int> Cells { get; } = [];

    /// <summary>The statues stood so far, and the pits dug.</summary>
    internal List<GardenStatueSpot> Statues { get; } = [];
    internal List<GardenPit> Pits { get; } = [];

    /// <summary>The nooks that are made easier to see (<see cref="GardenNookFurnisher"/>).</summary>
    internal HashSet<GardenNook> Marked { get; } = [];

    /// <summary>The cells written last (<see cref="PutLast"/>), and those no plant grows in.</summary>
    internal Dictionary<GardenCell, int> Last { get; } = [];
    internal HashSet<GardenCell> Bare { get; } = [];

    /// <summary>Whether something was written to the cell, open air included.</summary>
    internal bool IsTaken(GardenCell cell) => Cells.ContainsKey(cell);

    /// <summary>The block written to the cell; air where nothing was.</summary>
    internal ushort BlockAt(GardenCell cell) =>
        Cells.TryGetValue(cell, out var packed) ? StructureCell.BlockOf(packed) : BlockType.Air;

    /// <summary>Writes <paramref name="block"/>, its front along the local (<paramref name="du"/>, <paramref name="dv"/>) if
    /// it has one, or state 0.</summary>
    internal void Put(GardenCell cell, ushort block, int du = 0, int dv = 1) =>
        Cells[cell] = GardenDressing.Turned(site, block, du, dv);

    /// <summary>Writes <paramref name="block"/> with the state byte <paramref name="state"/>.</summary>
    internal void PutState(GardenCell cell, ushort block, byte state) => Cells[cell] = StructureCell.Pack(block, state);

    /// <summary>Writes <paramref name="block"/> once everything else of the garden is laid out, over whatever is there:
    /// nothing that looks for a place, a mural's above all, knows of it. For what was added to a kind of puzzle after worlds
    /// were saved with it, which must not move anything else in them.</summary>
    internal void PutLast(GardenCell cell, ushort block, byte state) => Last[cell] = StructureCell.Pack(block, state);

    /// <summary>The block the cell ends up with, one written last included.</summary>
    internal ushort LaidAt(GardenCell cell) => Last.TryGetValue(cell, out var packed) ? StructureCell.BlockOf(packed) : BlockAt(cell);

    /// <summary>Stands a statue: its two cells, and its place among the garden's.</summary>
    internal void Stand(GardenStatueSpot spot)
    {
        Put(new GardenCell(spot.U, spot.Y, spot.V), GardenPalette.StatueOf(spot.Sign));
        Put(new GardenCell(spot.U, spot.Y + 1, spot.V), GardenPalette.StatueUpper);
        Statues.Add(spot);
    }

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
