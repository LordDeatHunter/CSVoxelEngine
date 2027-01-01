using System.IO;
using Silk.NET.Core;
using Silk.NET.Windowing;
using StbImageSharp;

namespace VoxelEngine.Platform;

/// <summary>
/// The window's icon for the title bar and taskbar: the player-made pickaxe sprite the
/// <c>.exe</c> icon is cut from (<c>tools/generate-app-icon.py</c>), scaled by nearest neighbor
/// to 256 px so the pixel art stays crisp.
/// </summary>
public static class WindowIcon
{
    private const string SpritePath = "assets/textures/items/tools/iron_pickaxe.png";
    private const int SpriteSize = 32;
    private const int IconSize = 256;

    /// <summary>
    /// Sets the window's icon. Call once the native window exists (on its Load event), since
    /// GLFW has no window handle to attach an icon to before that.
    /// </summary>
    public static void Apply(IWindow window)
    {
        using var stream = File.OpenRead(SpritePath);
        var sprite = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        var pixels = Upscale(sprite.Data, sprite.Width, sprite.Height, IconSize / SpriteSize);
        window.SetWindowIcon(new[] { new RawImage(IconSize, IconSize, pixels) });
    }

    /// <summary>
    /// Nearest-neighbor enlargement of an RGBA image by a whole factor: every source pixel becomes a
    /// <paramref name="factor"/> by <paramref name="factor"/> block, so no pixel gets blended.
    /// </summary>
    private static byte[] Upscale(byte[] rgba, int width, int height, int factor)
    {
        int outWidth = width * factor;
        var output = new byte[outWidth * height * factor * 4];
        for (int y = 0; y < height * factor; y++)
        {
            int sourceRow = y / factor * width;
            for (int x = 0; x < outWidth; x++)
            {
                int source = (sourceRow + x / factor) * 4;
                int target = (y * outWidth + x) * 4;
                output[target] = rgba[source];
                output[target + 1] = rgba[source + 1];
                output[target + 2] = rgba[source + 2];
                output[target + 3] = rgba[source + 3];
            }
        }
        return output;
    }
}
