using System.Collections.Generic;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WikiExport;

/// <summary>
/// What changed in a grown tree's cells from one growth step to the next. A step is not just the
/// previous one plus new cells: wood thickens bottom-up, trunk shells appear and leaves come and go
/// as tips stop being tips, so a step carries the cells to write and the cells to remove.
/// </summary>
public static class TreeStepDiff
{
    /// <summary>A wood cell (the species' wood, drawn by its thickness and parent direction).</summary>
    public const byte WoodKind = 0;

    /// <summary>A leaf cell of the species.</summary>
    public const byte LeafKind = 1;

    /// <summary>Any other cell the tree grows, drawn as a plain cube of its block: a hanging vine, a climbing spiral's pad.</summary>
    public const byte OtherKind = 2;

    /// <summary>One cell as the wiki draws it: its kind (<see cref="WoodKind"/>, <see cref="LeafKind"/>,
    /// <see cref="OtherKind"/>) plus its state byte.</summary>
    public readonly record struct Cell(byte Kind, byte State);

    /// <summary>The cells to write (new or changed) and the cells to remove, as flat int arrays.</summary>
    /// <param name="Set">x, y, z, kind, state, repeated.</param>
    /// <param name="Del">x, y, z, repeated.</param>
    public readonly record struct Step(int[] Set, int[] Del);

    /// <summary>The cells keyed by position, the later of two cells at one position winning.</summary>
    public static Dictionary<(int X, int Y, int Z), Cell> ToMap(IReadOnlyList<TreeCell> cells, TreeSpecies species)
    {
        var map = new Dictionary<(int X, int Y, int Z), Cell>(cells.Count);
        foreach (var c in cells)
            map[(c.X, c.Y, c.Z)] = new Cell(KindOf(c.Block, species), c.State);
        return map;
    }

    /// <summary>How the wiki draws a cell of <paramref name="block"/> grown by <paramref name="species"/>.</summary>
    public static byte KindOf(ushort block, TreeSpecies species) =>
        block == species.WoodId ? WoodKind : species.LeavesId != 0 && block == species.LeavesId ? LeafKind : OtherKind;

    /// <summary>The step that turns <paramref name="previous"/> into <paramref name="current"/>.</summary>
    public static Step Between(Dictionary<(int X, int Y, int Z), Cell> previous, Dictionary<(int X, int Y, int Z), Cell> current)
    {
        var set = new List<int>();
        foreach (var (p, cell) in current)
        {
            if (previous.TryGetValue(p, out var before) && before == cell) continue;
            set.AddRange([p.X, p.Y, p.Z, cell.Kind, cell.State]);
        }

        var del = new List<int>();
        foreach (var p in previous.Keys)
        {
            if (current.ContainsKey(p)) continue;
            del.AddRange([p.X, p.Y, p.Z]);
        }
        return new Step([.. set], [.. del]);
    }

    /// <summary>Applies a step to a cell map in place (what the wiki viewer does as the slider moves).</summary>
    public static void Apply(Dictionary<(int X, int Y, int Z), Cell> map, Step step)
    {
        for (var i = 0; i < step.Del.Length; i += 3)
            map.Remove((step.Del[i], step.Del[i + 1], step.Del[i + 2]));
        for (var i = 0; i < step.Set.Length; i += 5)
            map[(step.Set[i], step.Set[i + 1], step.Set[i + 2])] = new Cell((byte)step.Set[i + 3], (byte)step.Set[i + 4]);
    }
}
