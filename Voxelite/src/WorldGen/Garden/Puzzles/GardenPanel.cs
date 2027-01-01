using System;
using System.Collections.Generic;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>
/// A picture on a garden's stone: which cells carry it, which way it is read and its icons, in a row or a grid. Nothing of
/// it is in the blocks: it follows from the garden's hash like the rest of the furniture, so every side draws the same one
/// (<c>GardenPanelPass</c>), as long as the stone still stands. A mural is one to three blocks in a wall, read from
/// inside; a dial or a sign stone stands free and shows its one block's picture on all four sides.
/// </summary>
public sealed class GardenPanel
{
    // The most icons a block of the panel holds side by side
    private const int IconsPerBlock = 2;
    internal const int MostBlocks = 3;

    /// <summary>The panel's leftmost cell, for somebody reading it.</summary>
    public required GardenCell Cell { get; init; }

    /// <summary>The wall it is set in, or null for a stone that stands free.</summary>
    public required GardenFace? Wall { get; init; }

    /// <summary>The blocks it spans, left to right.</summary>
    public int Width { get; init; } = 1;

    /// <summary>The picture, left to right.</summary>
    public required GardenGlyph[] Glyphs { get; init; }

    /// <summary>The icons in a row where the picture is a grid, its rows from the top down; 0 for a single row.</summary>
    public int Columns { get; init; }

    /// <summary>The piece of the room's puzzle whose living part says what the panel shows
    /// (<c>LivePuzzle.FaceOf</c>), or -1 for a picture that never changes.</summary>
    public int Piece { get; init; } = -1;

    /// <summary>The panel's cells, left to right.</summary>
    public IEnumerable<GardenCell> Cells
    {
        get
        {
            var (du, dv) = Wall is { } wall ? RightOf(wall.Outward.DU, wall.Outward.DV) : (0, 0);
            for (var i = 0; i < Width; i++) yield return Cell with { U = Cell.U + du * i, V = Cell.V + dv * i };
        }
    }

    /// <summary>The blocks a picture of <paramref name="glyphs"/> icons needs.</summary>
    internal static int WidthFor(int glyphs) => Math.Clamp((glyphs + IconsPerBlock - 1) / IconsPerBlock, 1, MostBlocks);

    /// <summary>The direction to the right of somebody looking along the horizontal (<paramref name="x"/>,
    /// <paramref name="z"/>), in the world or in a garden's frame alike.</summary>
    internal static (int X, int Z) RightOf(int x, int z) => (-z, x);

    /// <summary>One icon laid out on a panel: its middle and its side in blocks, from the panel's lower left corner.</summary>
    internal readonly record struct Mark(GardenIcon Icon, float X, float Y, float Size);

    /// <summary>Lays <paramref name="glyphs"/> out as a grid of <paramref name="columns"/> in the middle of
    /// <paramref name="width"/> blocks, its rows from the top down; a grid's icons have no dots.</summary>
    internal static IEnumerable<Mark> LayOutGrid(IReadOnlyList<GardenGlyph> glyphs, int width, int columns)
    {
        const float margin = 0.09f;
        var rows = (glyphs.Count + columns - 1) / columns;
        var slot = Math.Min((width - 2f * margin) / columns, (1f - 2f * margin) / rows);
        var left = (width - slot * columns) / 2f;
        var top = (1f + slot * rows) / 2f;
        for (var i = 0; i < glyphs.Count; i++)
            yield return new Mark(glyphs[i].Icon, left + slot * (i % columns + 0.5f), top - slot * (i / columns + 0.5f), 0.94f * slot);
    }

    /// <summary>Lays <paramref name="glyphs"/> out over <paramref name="width"/> blocks: evenly spread icons as large as fit,
    /// each over its row of dots.</summary>
    internal static IEnumerable<Mark> LayOut(IReadOnlyList<GardenGlyph> glyphs, int width)
    {
        const float margin = 0.1f;
        var slot = Math.Min(1f, (width - 2f * margin) / Math.Max(1, glyphs.Count));
        var left = (width - slot * glyphs.Count) / 2f;
        for (var i = 0; i < glyphs.Count; i++)
        {
            var (icon, pips) = glyphs[i];
            var x = left + slot * (i + 0.5f);
            var size = Math.Min(0.94f * slot, pips > 0 ? 0.56f : 0.7f);
            yield return new Mark(icon, x, pips > 0 ? 0.6f : 0.5f, size);
            var step = Math.Min(0.11f, 0.94f * slot / Math.Max(1, pips));
            for (var p = 0; p < pips; p++)
                yield return new Mark(GardenIcon.Pip, x + step * (p - (pips - 1) * 0.5f), 0.22f, step * 0.9f);
        }
    }
}
