using System.IO;

namespace VoxelEngine.Graphics;

/// <summary>Writes RGBA pixels read back from GL (rows bottom-first) as a PNG (rows top-first).</summary>
public static class PngFile
{
    /// <summary>Flips <paramref name="pixels"/> to top-first in place and writes them to <paramref name="path"/>,
    /// creating its folder.</summary>
    public static unsafe void WriteBottomFirst(byte[] pixels, int width, int height, string path)
    {
        var rowBytes = width * 4;
        var row = new byte[rowBytes];
        for (var y = 0; y < height / 2; y++)
        {
            System.Buffer.BlockCopy(pixels, y * rowBytes, row, 0, rowBytes);
            System.Buffer.BlockCopy(pixels, (height - 1 - y) * rowBytes, pixels, y * rowBytes, rowBytes);
            System.Buffer.BlockCopy(row, 0, pixels, (height - 1 - y) * rowBytes, rowBytes);
        }

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        fixed (byte* data = pixels)
        {
            using var stream = File.Create(path);
            new StbImageWriteSharp.ImageWriter().WritePng(data, width, height,
                StbImageWriteSharp.ColorComponents.RedGreenBlueAlpha, stream);
        }
    }
}
