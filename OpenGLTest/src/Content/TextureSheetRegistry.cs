using System;
using System.Collections.Generic;

namespace VoxelEngine.Content;

/// <summary>
/// One block texture laid out as a spritesheet: a grid of <see cref="Cols"/> by <see cref="Rows"/> cells
/// read left to right, top to bottom, of which the first <see cref="Frames"/> are animation frames. A cell is a
/// pattern <see cref="Span"/> blocks wide and high, so a surface does not repeat on every block: each frame is sliced
/// into <see cref="LayersPerFrame"/> tile-sized layers (its blocks row by row from the top-left), frame by frame. All of
/// them lie in the sheet array (<see cref="VoxelEngine.Graphics.TextureAtlas.BuildSheets"/>); the block atlas holds the
/// first frame alone, its very first layer under the texture's own name, which is what a mesh carries. The world shader
/// picks the frame by the clock and the block of the pattern by world position (<c>SheetPlace</c> in test-fragment.glsl).
/// </summary>
/// <param name="Texture">The texture's file name without extension, under <c>assets/textures/blocks</c>.</param>
/// <param name="Cols">Cells across the texture.</param>
/// <param name="Rows">Cells down the texture.</param>
/// <param name="Frames">Frames used, from the top-left cell.</param>
/// <param name="Fps">Frames per second the fluid shader cycles through them at.</param>
/// <param name="Span">Blocks one frame's pattern spans each way; 1 is a frame of one tile.</param>
public sealed record TextureSheet(string Texture, int Cols, int Rows, int Frames, float Fps, int Span = 1)
{
    /// <summary>The widest pattern a sheet may declare, in blocks: past it the layers a sheet costs
    /// (<see cref="LayerCount"/>) outgrow what the repeat hides.</summary>
    public const int MaxSpan = 8;

    /// <summary>Layers one frame takes: one per block of the pattern.</summary>
    public int LayersPerFrame => Span * Span;

    /// <summary>Layers of the sheet array the whole sheet takes.</summary>
    public int LayerCount => Frames * LayersPerFrame;

    /// <summary>The layer, counted from the sheet's first, of block (<paramref name="blockX"/>,
    /// <paramref name="blockY"/>) of frame <paramref name="frame"/>'s pattern: the layout the shader steps through.</summary>
    public int LayerOf(int frame, int blockX, int blockY) => frame * LayersPerFrame + blockY * Span + blockX;
}

/// <summary>
/// Every spritesheet a block or a molten material declares, collected by their loaders during
/// <see cref="ContentRegistry.Load"/>. Read by <see cref="VoxelEngine.Graphics.TextureAtlas"/> when it
/// slices the block textures and by the render setup for the frame rate, so it is read-only after load.
/// </summary>
public static class TextureSheetRegistry
{
    private static readonly List<TextureSheet> Sheets = [];

    /// <summary>Every declared spritesheet, in the order their layers lie in the sheet array.</summary>
    public static IReadOnlyList<TextureSheet> All => Sheets;

    /// <summary>The spritesheet declared for <paramref name="texture"/>, or null when it is a plain tile.</summary>
    public static TextureSheet? TryGet(string texture)
    {
        foreach (var sheet in Sheets)
            if (sheet.Texture == texture)
                return sheet;
        return null;
    }

    internal static void Add(TextureSheet sheet)
    {
        if (TryGet(sheet.Texture) != null)
            throw new InvalidOperationException($"Two files declare the spritesheet texture '{sheet.Texture}'.");
        Sheets.Add(sheet);
    }

    internal static void Reset() => Sheets.Clear();
}
