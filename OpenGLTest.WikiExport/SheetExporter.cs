using System;
using System.IO;
using System.Numerics;
using StbImageSharp;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Graphics;

namespace VoxelEngine.WikiExport;

/// <summary>
/// Writes the spritesheet of every burning fluid (the lava) as the game shows it. The world shader does not show
/// a lava texel as stored (<see cref="LavaGlow"/>), and the sheet's alpha is a key, not opacity
/// (<see cref="LavaPatches"/>), so the raw file would play dark and half transparent on the wiki.
/// </summary>
public static class SheetExporter
{
    /// <summary>Writes <c>&lt;texture&gt;.png</c> into <paramref name="outDir"/> for each burning fluid with a
    /// spritesheet under <paramref name="blocksDir"/>; returns how many.</summary>
    public static int WriteAll(string outDir, string blocksDir)
    {
        var count = 0;
        var blocks = BlockType.ById;
        for (var id = 0; id < blocks.Length; id++)
        {
            if (blocks[id] is not { } type || !BurningFluid.Is((ushort)id) || type.FaceTiles.Length <= 4) continue;
            var texture = TextureAtlas.TileNames[type.FaceTiles[4]];
            if (TextureSheetRegistry.TryGet(texture) is null) continue;

            using var stream = File.OpenRead(Array.Find(TextureFolder.FilesUnder(blocksDir), f => Path.GetFileNameWithoutExtension(f) == texture)!);
            var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            var rows = Shown(image.Data, image.Width, image.Height);
            PngFile.WriteBottomFirst(rows, image.Width, image.Height, Path.Combine(outDir, texture + ".png"));
            count++;
        }
        return count;
    }

    /// <summary>A stored sheet's top-first RGBA texels as the shader shows them at the middle of its shimmer,
    /// opaque, rows bottom-first (as <see cref="PngFile.WriteBottomFirst"/> takes them).</summary>
    public static byte[] Shown(byte[] rgba, int width, int height)
    {
        var shown = new byte[rgba.Length];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var from = (y * width + x) * 4;
            var to = ((height - 1 - y) * width + x) * 4;
            var color = LavaGlow.Shown(new Vector3(rgba[from], rgba[from + 1], rgba[from + 2]) / 255f, LavaGlow.MeanShimmer);
            shown[to] = (byte)MathF.Round(color.X * 255f);
            shown[to + 1] = (byte)MathF.Round(color.Y * 255f);
            shown[to + 2] = (byte)MathF.Round(color.Z * 255f);
            shown[to + 3] = 255;
        }
        return shown;
    }
}
