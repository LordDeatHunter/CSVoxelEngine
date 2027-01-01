using System;
using System.Collections.Generic;
using System.IO;
using StbImageSharp;
using VoxelEngine.Graphics;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// The frames of a family of strips as the layers of one texture array of <see cref="FrameSize"/> texels, read off disk one
/// strip at a time; a smaller frame is scaled up by whole texels. GL-free.
/// </summary>
internal sealed class SpriteStripLayers
{
    /// <summary>The side of every layer, in texels.</summary>
    public const int FrameSize = 64;

    private readonly List<byte[]> _layers = [];

    /// <summary>Every frame added, RGBA, in array-layer order.</summary>
    public IReadOnlyList<byte[]> All => _layers;

    /// <summary>Adds the <paramref name="frames"/> frames of <paramref name="frameSize"/> texels the image
    /// <paramref name="png"/> holds side by side, and returns the layer of the first. Refused, naming
    /// <paramref name="source"/>, when the image is not that.</summary>
    public int Add(string png, int frameSize, int frames, string source)
    {
        using var stream = File.OpenRead(png);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        if (frames <= 0 || frameSize <= 0 || FrameSize % frameSize != 0
            || image.Width != frameSize * frames || image.Height != frameSize)
            throw new InvalidDataException($"{source}: {frames} frames of {frameSize} do not match the {image.Width}x{image.Height} strip.");

        var first = _layers.Count;
        for (var frame = 0; frame < frames; frame++)
            _layers.Add(ScaleUp(TextureLoader.CropFrame(image.Data, image.Width, image.Height, frames, 1, frame), frameSize));
        return first;
    }

    // A square frame of side `size` scaled to FrameSize by whole texels
    private static byte[] ScaleUp(byte[] rgba, int size)
    {
        if (size == FrameSize) return rgba;
        var factor = FrameSize / size;
        var scaled = new byte[FrameSize * FrameSize * 4];
        for (var y = 0; y < FrameSize; y++)
        for (var x = 0; x < FrameSize; x++)
            Buffer.BlockCopy(rgba, (y / factor * size + x / factor) * 4, scaled, (y * FrameSize + x) * 4, 4);
        return scaled;
    }
}
