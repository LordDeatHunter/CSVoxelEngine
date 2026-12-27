using System.IO;
using VoxelEngine.Graphics;
using VoxelEngine.Items;

namespace VoxelEngine.WikiExport;

/// <summary>Writes the sprite of every filled bucket as the game shows it: its file holds only the empty bucket, and the
/// liquid is laid over it at load (<see cref="FluidLayer"/>).</summary>
public static class BucketSpriteExporter
{
    /// <summary>Writes <c>&lt;item&gt;.png</c> into <paramref name="outDir"/> for each item with a fluid layer; returns how
    /// many.</summary>
    public static int WriteAll(string outDir)
    {
        var count = 0;
        foreach (var item in ItemRegistry.All)
        {
            if (item.FluidLayer == null) continue;
            var (pixels, width, height) = FluidLayerSprites.Compose(item, 0);
            var rows = new byte[pixels.Length];
            for (var y = 0; y < height; y++)
                System.Buffer.BlockCopy(pixels, y * width * 4, rows, (height - 1 - y) * width * 4, width * 4);
            PngFile.WriteBottomFirst(rows, width, height, Path.Combine(outDir, item.SourceName + ".png"));
            count++;
        }
        return count;
    }
}
