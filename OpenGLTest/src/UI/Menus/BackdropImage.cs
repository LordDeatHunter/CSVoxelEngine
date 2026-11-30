using System;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The CPU work that turns a captured frame into the menu's backdrop, GL-free: shrink it by whole steps with a box
/// average (cheap, and it already softens), then blur it with a separable box blur, so it reads as a soft, out-of-focus
/// view behind the menu's cards. Pixels are tightly packed RGBA; row order is kept as given.
/// </summary>
public static class BackdropImage
{
    /// <summary>
    /// <paramref name="pixels"/> (<paramref name="width"/> by <paramref name="height"/>) averaged down by the smallest
    /// whole factor that brings the width to <paramref name="maxWidth"/> or under; the image itself when it already fits.
    /// </summary>
    public static (byte[] Pixels, int Width, int Height) Shrink(byte[] pixels, int width, int height, int maxWidth)
    {
        var factor = Math.Max(1, (width + maxWidth - 1) / maxWidth);
        if (factor == 1)
            return (pixels, width, height);
        var w = width / factor;
        var h = height / factor;
        var result = new byte[w * h * 4];
        var cell = factor * factor;
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        for (var c = 0; c < 4; c++)
        {
            var sum = 0;
            for (var dy = 0; dy < factor; dy++)
            for (var dx = 0; dx < factor; dx++)
                sum += pixels[((y * factor + dy) * width + x * factor + dx) * 4 + c];
            result[(y * w + x) * 4 + c] = (byte)((sum + cell / 2) / cell);
        }
        return (result, w, h);
    }

    /// <summary>A box blur of <paramref name="radius"/> pixels each way, horizontal then vertical, edges clamped; alpha
    /// is set opaque.</summary>
    public static byte[] Blur(byte[] pixels, int width, int height, int radius)
    {
        var pass = BlurPass(pixels, width, height, radius, horizontal: true);
        var result = BlurPass(pass, width, height, radius, horizontal: false);
        for (var i = 3; i < result.Length; i += 4)
            result[i] = 255;
        return result;
    }

    private static byte[] BlurPass(byte[] source, int width, int height, int radius, bool horizontal)
    {
        var result = new byte[source.Length];
        var span = 2 * radius + 1;
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        for (var c = 0; c < 3; c++)
        {
            var sum = 0;
            for (var k = -radius; k <= radius; k++)
            {
                var sx = horizontal ? Math.Clamp(x + k, 0, width - 1) : x;
                var sy = horizontal ? y : Math.Clamp(y + k, 0, height - 1);
                sum += source[(sy * width + sx) * 4 + c];
            }
            result[(y * width + x) * 4 + c] = (byte)((sum + span / 2) / span);
        }
        return result;
    }
}
