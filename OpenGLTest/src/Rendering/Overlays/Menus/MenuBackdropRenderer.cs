using System;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.UI;
using VoxelEngine.UI.Menus;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Overlays.Menus;

/// <summary>
/// The snapshot behind the menus (<see cref="MenuBackdrop"/>), drifting slowly under a dim gradient, or, with none,
/// pure black (the main menu) or a plain dark ground (the loading screen). The main menu shows the most recently played world's, blurred and dimmed so its cards stay readable;
/// the loading screen shows the world being loaded's a little clearer (<see cref="BackdropImage"/>). Each keeps its
/// own texture, loaded when its path changes. Built by <see cref="MenuRenderer"/>; render thread only.
/// </summary>
internal sealed class MenuBackdropRenderer(GL gl, UIRenderer ui) : IDisposable
{
    private static readonly BevelStyle MenuDim = BevelStyle.Gradient(new Rgba(8, 6, 12, 110), new Rgba(8, 6, 12, 170));
    private static readonly BevelStyle LoadingDim = BevelStyle.Gradient(new Rgba(8, 6, 12, 70), new Rgba(8, 6, 12, 130));
    // The loading screen with no snapshot (a new world, a server): dark, but not flat, so its tiles catch the light
    private static readonly BevelStyle LoadingPlain = BevelStyle.Gradient(UiTheme.Bevels.InsetHover.FillTop, UiTheme.Look.Backdrop);

    private Picture _menu;
    private Picture _loading;

    // One screen's picture: the file it came from and its softened texture (0: none, draw black)
    private struct Picture
    {
        public string? Path;
        public uint Texture;
        public Vector2 Size;
    }

    /// <summary>Draws the main menu's backdrop for <paramref name="path"/> (null: black) at <paramref name="time"/>.</summary>
    internal void DrawMenu(string? path, float time)
    {
        if (path != _menu.Path)
            Load(ref _menu, path, BackdropImage.ForMenu);
        Draw(_menu, MenuDim, null, time);
    }

    /// <summary>Draws the loading screen's backdrop for <paramref name="path"/> (null: the plain ground) at <paramref name="time"/>.</summary>
    internal void DrawLoading(string? path, float time)
    {
        if (path != _loading.Path)
            Load(ref _loading, path, BackdropImage.ForLoading);
        Draw(_loading, LoadingDim, LoadingPlain, time);
    }

    /// <summary>Drops both pictures, so the next draw reads its file again (a world's snapshot was retaken).</summary>
    internal void Forget()
    {
        Load(ref _menu, null, BackdropImage.ForMenu);
        Load(ref _loading, null, BackdropImage.ForLoading);
    }

    private void Draw(Picture picture, BevelStyle dim, BevelStyle? plain, float time)
    {
        var screen = ui.ScreenSize;
        if (picture.Texture == 0)
        {
            if (plain is { } ground)
                ui.Bevel.Draw(UiRect.FromTopLeft(Vector2.Zero, screen), ground);
            else
                ui.DrawRect(screen * 0.5f, screen, Rgba.Black);
            return;
        }
        var cover = MenuBackdrop.Cover(screen, picture.Size, time);
        ui.DrawTexture(cover.Center, cover.Size, picture.Texture);
        ui.Bevel.Draw(UiRect.FromTopLeft(Vector2.Zero, screen), dim);
    }

    // Swaps a picture's texture; a missing or broken file falls back to black
    private void Load(ref Picture picture, string? path,
        Func<byte[], int, int, (byte[] Pixels, int Width, int Height)> soften)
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
            var (pixels, width, height) = soften(image.Data, image.Width, image.Height);
            picture.Texture = TextureLoader.Upload(gl, pixels, width, height);
            picture.Size = new Vector2(width, height);
            // Smooth when stretched over the screen: the shared upload samples nearest
            gl.BindTexture(TextureTarget.Texture2DArray, picture.Texture);
            gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
            gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
            gl.BindTexture(TextureTarget.Texture2DArray, 0);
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
