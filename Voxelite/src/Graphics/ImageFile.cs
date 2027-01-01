using System.IO;
using StbImageSharp;
using VoxelEngine.Startup;

namespace VoxelEngine.Graphics;

/// <summary>Reads a picture file as top-first RGBA.</summary>
internal static class ImageFile
{
    internal static readonly FilesAhead<ImageResult> Ahead = new(Read);

    internal static ImageResult Load(string path) => Ahead.Take(path);

    private static ImageResult Read(string path)
    {
        using var stream = File.OpenRead(path);
        return ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
    }
}
