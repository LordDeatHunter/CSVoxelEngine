using System;

namespace VoxelEngine.UI.Menus;

/// <summary>
/// The CPU work on a world's snapshot, GL-free. A captured frame is shrunk by whole steps with a box average and kept
/// sharp (<see cref="ForSaving"/>); each screen softens it when it loads it: the main menu shrinks it further and blurs
/// it into a soft, out-of-focus view behind its cards (<see cref="ForMenu"/>), the loading screen blurs it only a
/// little (<see cref="ForLoading"/>). A snapshot from before that, saved small and already blurred, is shown as it is
/// by both. Pixels are tightly packed RGBA; row order is kept as given.
/// </summary>
public static class BackdropImage
{
    /// <summary>A captured frame as a world keeps it: at most <see cref="LoadingMosaicConfig.SnapshotWidth"/> wide, not blurred.</summary>
    public static (byte[] Pixels, int Width, int Height) ForSaving(byte[] pixels, int width, int height) =>
        Shrink(pixels, width, height, LoadingMosaicConfig.SnapshotWidth);

    /// <summary>Whether a snapshot of this width was saved already softened (the older, small kind).</summary>
    public static bool IsPreSoftened(int width) => width <= LoadingMosaicConfig.MenuWidth;

    /// <summary>The main menu's picture of a snapshot: shrunk to <see cref="LoadingMosaicConfig.MenuWidth"/> and blurred.</summary>
    public static (byte[] Pixels, int Width, int Height) ForMenu(byte[] pixels, int width, int height)
    {
        if (IsPreSoftened(width))
            return (pixels, width, height);
        var (small, w, h) = Shrink(pixels, width, height, LoadingMosaicConfig.MenuWidth);
        return (Blur(small, w, h, LoadingMosaicConfig.MenuBlurRadius), w, h);
    }

    /// <summary>The loading screen's picture of a snapshot: its full size, blurred a little.</summary>
    public static (byte[] Pixels, int Width, int Height) ForLoading(byte[] pixels, int width, int height) =>
        IsPreSoftened(width)
            ? (pixels, width, height)
            : (Blur(pixels, width, height, LoadingMosaicConfig.LoadingBlurRadius), width, height);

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
