using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StbImageSharp;
using VoxelEngine.Data;
using VoxelEngine.Items;

namespace VoxelEngine.Graphics;

/// <summary>
/// The pixels of a filled bucket (<see cref="FluidLayer"/>): the base sprite with one of the three drawn fluid sprites over
/// it, each of its colors swapped for the same step of the liquid's own ramp. The drawn files are never changed; every
/// liquid but water is recolored here, at load. GL-free.
/// </summary>
internal static class FluidLayerSprites
{
    private static readonly Lazy<ImageResult[]> Drawn = new(() =>
        [.. Enumerable.Range(1, FluidLayer.Levels).Select(level => Load($"assets/textures/items/buckets/bucket_fluid_{level}.png"))]);

    // The colors the layers are drawn in, darkest first: what a ramp's steps stand for
    private static readonly Lazy<Rgba[]> DrawnRamp = new(() =>
    {
        var colors = Drawn.Value.SelectMany(Texels).Where(c => c.A > 0).Distinct()
            .OrderBy(c => 0.299f * c.R + 0.587f * c.G + 0.114f * c.B).ToArray();
        return colors.Length == FluidLayer.Shades
            ? colors
            : throw new InvalidOperationException($"The bucket_fluid sprites use {colors.Length} colors; expected {FluidLayer.Shades}.");
    });

    /// <summary>The sprite of <paramref name="item"/> in look <paramref name="frame"/>.</summary>
    internal static (byte[] Pixels, int Width, int Height) Compose(Item item, int frame)
    {
        var sprite = Load(item.TexturePath);
        var (level, ramp, _) = item.FluidLayer!.LookOf(frame);
        var layer = LayerFor(item, sprite, level);
        for (var i = 0; i < layer.Data.Length; i += 4)
        {
            if (layer.Data[i + 3] == 0) continue;
            var color = TexelAt(layer, i);
            if (ramp != null) color = ramp[Array.IndexOf(DrawnRamp.Value, color)];
            (sprite.Data[i], sprite.Data[i + 1], sprite.Data[i + 2]) = (color.R, color.G, color.B);
        }
        return (sprite.Data, sprite.Width, sprite.Height);
    }

    /// <summary>The emissive mask of that look: the liquid alone where it glows, nothing where it does not.</summary>
    internal static (byte[] Pixels, int Width, int Height) Glow(Item item, int frame)
    {
        var (level, _, glows) = item.FluidLayer!.LookOf(frame);
        var layer = Drawn.Value[level - 1];
        var mask = new byte[layer.Data.Length];
        for (var i = 0; i < mask.Length; i += 4)
            mask[i] = mask[i + 1] = mask[i + 2] = mask[i + 3] = glows ? layer.Data[i + 3] : (byte)0;
        return (mask, layer.Width, layer.Height);
    }

    private static ImageResult LayerFor(Item item, ImageResult sprite, int level)
    {
        var layer = Drawn.Value[level - 1];
        return layer.Width == sprite.Width && layer.Height == sprite.Height
            ? layer
            : throw new InvalidOperationException(
                $"Item '{item.TexturePath}' is {sprite.Width}x{sprite.Height}, but its fluid layer is {layer.Width}x{layer.Height}.");
    }

    private static IEnumerable<Rgba> Texels(ImageResult image)
    {
        for (var i = 0; i < image.Data.Length; i += 4) yield return TexelAt(image, i);
    }

    private static Rgba TexelAt(ImageResult image, int offset) =>
        new(image.Data[offset], image.Data[offset + 1], image.Data[offset + 2], image.Data[offset + 3]);

    private static ImageResult Load(string path)
    {
        using var stream = File.OpenRead(path);
        return ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
    }
}
