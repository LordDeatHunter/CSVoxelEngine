using System.IO;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Graphics;

namespace VoxelEngine.WikiExport;

/// <summary>Writes the block tiles no texture file holds as such: the painted icon tiles (<see cref="PaintedTiles"/>) and
/// each turf sheet's own top (<see cref="TurfSheets"/>), under the names the block models use.</summary>
public static class MadeTileExporter
{
    /// <summary>Writes <c>&lt;tile&gt;.png</c> into <paramref name="outDir"/> for each, made from the textures in
    /// <paramref name="blocksDir"/>; returns how many.</summary>
    public static int WriteAll(string outDir, string blocksDir)
    {
        var tiles = TextureAtlas.Decode(blocksDir);
        var (width, height) = (TextureAtlas.TileWidth, TextureAtlas.TileHeight);
        string[] names = [.. PaintedTiles.All.Select(t => t.Name), .. TurfSheets.All];
        foreach (var name in names)
        {
            var rows = new byte[width * height * 4];
            for (var y = 0; y < height; y++)
                System.Buffer.BlockCopy(tiles[name], y * width * 4, rows, (height - 1 - y) * width * 4, width * 4);
            PngFile.WriteBottomFirst(rows, width, height, Path.Combine(outDir, name + ".png"));
        }
        return names.Length;
    }
}
