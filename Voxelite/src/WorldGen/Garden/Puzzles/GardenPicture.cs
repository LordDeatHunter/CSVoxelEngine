using System;

namespace VoxelEngine.WorldGen.Garden.Puzzles;

/// <summary>A picture a puzzle wants on a mural: one row of icons, or with <paramref name="Columns"/> a grid of that many,
/// its rows from the top down.</summary>
internal readonly record struct GardenPicture(GardenGlyph[] Glyphs, int Columns = 0)
{
    /// <summary>The blocks it needs side by side.</summary>
    internal int Width => Columns == 0
        ? GardenPanel.WidthFor(Glyphs.Length)
        : Math.Clamp((int)MathF.Ceiling(Columns * Columns / (float)Glyphs.Length), 1, GardenPanel.MostBlocks);
}
