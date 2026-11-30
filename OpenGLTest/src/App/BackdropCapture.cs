using System;
using System.Threading.Tasks;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;
using VoxelEngine.UI.Menus;
using VoxelEngine.VisualTest;

namespace VoxelEngine.App;

/// <summary>
/// Takes a saved world's menu backdrop (<see cref="Saves.WorldBackdrop"/>): once each time its pause menu opens, the frame's
/// world image is read back before the UI pass draws over it, shrunk and blurred (<see cref="BackdropImage"/>) and
/// written beside the world's save on a worker. Owned by Program; render thread only.
/// </summary>
internal sealed class BackdropCapture
{
    // The backdrop's width in pixels before it is stretched over the menu: small, since it is blurred anyway
    private const int MaxWidth = 480;
    private const int BlurRadius = 3;

    private bool _taken;

    /// <summary>Call right after the world pass and before the UI pass: captures the backdrop to <paramref name="path"/>
    /// the first frame <paramref name="paused"/> holds, and re-arms once the pause menu closes. A world with nowhere to
    /// keep it (a client's, a storeless one) passes a null path and is skipped.</summary>
    internal void Update(GL gl, Vector2D<int> framebuffer, bool paused, string? path)
    {
        if (!paused)
        {
            _taken = false;
            return;
        }
        if (_taken || path == null || framebuffer.X <= 0 || framebuffer.Y <= 0) return;
        _taken = true;

        var pixels = VisualCapture.ReadPixels(gl, framebuffer.X, framebuffer.Y);
        Task.Run(() =>
        {
            try
            {
                var (small, w, h) = BackdropImage.Shrink(pixels, framebuffer.X, framebuffer.Y, MaxWidth);
                PngFile.WriteBottomFirst(BackdropImage.Blur(small, w, h, BlurRadius), w, h, path);
            }
            catch (Exception e)
            {
                Log.Warn($"Menu backdrop not saved ({path}): {e.Message}");
            }
        });
    }
}
