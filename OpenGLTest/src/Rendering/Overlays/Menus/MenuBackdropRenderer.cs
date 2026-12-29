using System;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.UI;
using VoxelEngine.UI.Look;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The snapshot behind the menus (<see cref="MenuBackdrop"/>), drifting slowly under a dim gradient, or, with none,
/// the look's own floor (the main menu) or a plain dark ground (the loading screen). The main menu shows the most recently played
/// world's, clear on the main page and dimmed behind the panels of the others; the loading screen shows the world being
/// loaded's, a little blurred (<see cref="BackdropImage"/>). Each keeps its
/// own texture, loaded when its path changes. Built by <see cref="MenuRenderer"/>; render thread only.
/// </summary>
internal sealed class MenuBackdropRenderer(GL gl, UIRenderer ui) : IDisposable
{
    private static readonly BevelStyle MenuDim = BevelStyle.Gradient(new Rgba(8, 6, 12, 80), new Rgba(8, 6, 12, 120));
    // The main page leaves the picture open
    private static readonly BevelStyle MainDim = BevelStyle.Gradient(new Rgba(8, 6, 12, 16), new Rgba(8, 6, 12, 48));
    private static readonly BevelStyle LoadingDim = BevelStyle.Gradient(new Rgba(8, 6, 12, 70), new Rgba(8, 6, 12, 130));
    // The loading screen with no snapshot (a new world, a server): dark, but not flat, so its tiles catch the light
    private static readonly BevelStyle LoadingPlain = BevelStyle.Gradient(UiTheme.Bevels.InsetHover.FillTop, UiTheme.Look.Backdrop);

    private Picture _menu;
    private Picture _loading;

    // One screen's picture: the file it came from and its softened texture (0: none)
    private struct Picture
    {
        public string? Path;
        public uint Texture;
        public Vector2 Size;
    }

    /// <summary>Draws the main menu's backdrop for <paramref name="path"/> (null: the look's floor) at
    /// <paramref name="time"/>, left <paramref name="clear"/> on the main page.</summary>
    internal void DrawMenu(string? path, bool clear, float time)
    {
        if (path != _menu.Path)
            Load(ref _menu, path, null);
        var dim = clear ? MainDim : MenuDim;
        if (_menu.Texture != 0)
        {
            Draw(_menu, dim, time);
            return;
        }
        var screen = UiRect.FromTopLeft(Vector2.Zero, ui.ScreenSize);
        ui.Bevel.Skin.Draw(screen, SkinSheet.Floor);
        ui.Bevel.Draw(screen, dim);
    }

    /// <summary>Draws the loading screen's backdrop for <paramref name="path"/> (null: the plain ground) at <paramref name="time"/>.</summary>
    internal void DrawLoading(string? path, float time)
    {
        if (path != _loading.Path)
            Load(ref _loading, path, BackdropImage.ForLoading);
        if (_loading.Texture != 0)
            Draw(_loading, LoadingDim, time);
        else
            ui.Bevel.Draw(UiRect.FromTopLeft(Vector2.Zero, ui.ScreenSize), LoadingPlain);
    }

    /// <summary>Drops both pictures, so the next draw reads its file again (a world's snapshot was retaken).</summary>
    internal void Forget()
    {
        Load(ref _menu, null, null);
        Load(ref _loading, null, null);
    }

    private void Draw(Picture picture, BevelStyle dim, float time)
    {
        var screen = ui.ScreenSize;
        var cover = MenuBackdrop.Cover(screen, picture.Size, time);
        ui.DrawTexture(cover.Center, cover.Size, picture.Texture);
        ui.Bevel.Draw(UiRect.FromTopLeft(Vector2.Zero, screen), dim);
    }

    // Swaps a picture's texture; a missing or broken file leaves none
    private void Load(ref Picture picture, string? path,
        Func<byte[], int, int, (byte[] Pixels, int Width, int Height)>? soften)
    {
        picture.Path = path;
        if (picture.Texture != 0)
        {
            gl.DeleteTexture(picture.Texture);
            picture.Texture = 0;
        }
        if (path == null) return;
        try
        {
            using var stream = File.OpenRead(path);
            var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            var (pixels, width, height) = soften?.Invoke(image.Data, image.Width, image.Height)
                                          ?? (image.Data, image.Width, image.Height);
            picture.Texture = TextureLoader.UploadSmooth(gl, pixels, width, height);
            picture.Size = new Vector2(width, height);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Log.Warn($"Menu backdrop '{path}' not loaded: {e.Message}");
        }
    }

    public void Dispose()
    {
        if (_menu.Texture != 0)
            gl.DeleteTexture(_menu.Texture);
        if (_loading.Texture != 0)
            gl.DeleteTexture(_loading.Texture);
    }
}
