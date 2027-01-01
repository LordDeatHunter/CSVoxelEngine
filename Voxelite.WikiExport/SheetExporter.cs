using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using StbImageSharp;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Graphics;

namespace VoxelEngine.WikiExport;

/// <summary>
/// Writes every fluid block's spritesheet as the wiki plays it. Their alpha is never opacity (lava's is a key,
/// <see cref="LavaPatches"/>, water's the net of light on its bed), so the raw files would play half transparent;
/// and the world shader does not show a lava texel as stored (<see cref="LavaGlow"/>), so that one would play dark too.
/// </summary>
public static class SheetExporter
{
    /// <summary>Writes <c>&lt;texture&gt;.png</c> into <paramref name="outDir"/> for each fluid with a
    /// spritesheet under <paramref name="blocksDir"/>; returns how many.</summary>
    public static int WriteAll(string outDir, string blocksDir)
    {
        var written = new HashSet<string>();
        var blocks = BlockType.ById;
        for (var id = 0; id < blocks.Length; id++)
        {
            if (blocks[id] is not { } type || type.FaceTiles.Length <= 4) continue;
            var texture = TextureAtlas.TileNames[type.FaceTiles[4]];
            if (TextureSheetRegistry.TryGet(texture) is null || !written.Add(texture)) continue;

            using var stream = File.OpenRead(Array.Find(TextureFolder.FilesUnder(blocksDir), f => Path.GetFileNameWithoutExtension(f) == texture)!);
            var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            var rows = Shown(image.Data, image.Width, image.Height, BurningFluid.Is((ushort)id));
            PngFile.WriteBottomFirst(rows, image.Width, image.Height, Path.Combine(outDir, texture + ".png"));
        }
        return written.Count;
    }

    /// <summary>A stored sheet's top-first RGBA texels opaque, rows bottom-first (as
    /// <see cref="PngFile.WriteBottomFirst"/> takes them); a glowing one as the shader shows it at the middle of its
    /// shimmer.</summary>
    public static byte[] Shown(byte[] rgba, int width, int height, bool glows)
    {
        var shown = new byte[rgba.Length];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var from = (y * width + x) * 4;
            var to = ((height - 1 - y) * width + x) * 4;
            var color = new Vector3(rgba[from], rgba[from + 1], rgba[from + 2]) / 255f;
            if (glows) color = LavaGlow.Shown(color, LavaGlow.MeanShimmer);
            shown[to] = (byte)MathF.Round(color.X * 255f);
            shown[to + 1] = (byte)MathF.Round(color.Y * 255f);
            shown[to + 2] = (byte)MathF.Round(color.Z * 255f);
            shown[to + 3] = 255;
        }
        return shown;
    }
}
