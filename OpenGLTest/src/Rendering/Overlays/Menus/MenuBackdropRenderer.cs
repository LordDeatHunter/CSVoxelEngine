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
/// The main menu's backdrop (<see cref="MenuBackdrop"/>): the most recently played world's blurred snapshot drifting
/// slowly behind the cards under a dim gradient that keeps the cards readable, or, with none, a drawn dusk sky with
/// blocky clouds and two ridges of stepped hills. The snapshot's texture is loaded when the path changes and kept
/// for the loading screen that follows. Built by <see cref="MenuRenderer"/>; render thread only.
/// </summary>
internal sealed class MenuBackdropRenderer(GL gl, UIRenderer ui) : IDisposable
{
    private static readonly Rgba SkyTop = new(14, 18, 44);
    private static readonly Rgba SkyHorizon = new(156, 84, 78);
    private static readonly Rgba CloudColor = new(255, 228, 214, 34);
    private static readonly Rgba FarHills = new(58, 40, 70);
    private static readonly Rgba NearHills = new(24, 20, 36);
    private static readonly BevelStyle Dim = BevelStyle.Gradient(new Rgba(8, 6, 12, 110), new Rgba(8, 6, 12, 170));

    private string? _path;
    private uint _texture;
    private Vector2 _imageSize;

    /// <summary>Draws the backdrop for <paramref name="path"/> (null: the sky) at <paramref name="time"/>.</summary>
    internal void Draw(string? path, float time)
    {
        if (path != _path)
            Load(path);
        Draw(time);
    }

    /// <summary>Draws the backdrop last loaded (the loading screen keeps the menu's).</summary>
    internal void Draw(float time)
    {
        var screen = ui.ScreenSize;
        if (_texture == 0)
        {
            DrawSky(screen, time);
            return;
        }
        var cover = MenuBackdrop.Cover(screen, _imageSize, time);
        ui.DrawTexture(cover.Center, cover.Size, _texture);
        ui.Bevel.Draw(UiRect.FromTopLeft(Vector2.Zero, screen), Dim);
    }

    // The dusk gradient, the clouds and the two ridges, far then near
    private void DrawSky(Vector2 screen, float time)
    {
        ui.Bevel.Draw(UiRect.FromTopLeft(Vector2.Zero, screen), BevelStyle.Gradient(SkyTop, SkyHorizon));
        for (var i = 0; i < MenuBackdrop.CloudCount; i++)
        {
            var size = MenuBackdrop.CloudSize(i);
            var at = MenuBackdrop.Cloud(i, screen, size.X, time);
            // Three blocks: a long base and a raised middle, offset like a pixel cloud
            ui.DrawRect(at + size * 0.5f, size, CloudColor);
            ui.DrawRect(at + new Vector2(size.X * 0.5f, -size.Y * 0.25f), new Vector2(size.X * 0.5f, size.Y * 0.5f),
                CloudColor);
            ui.DrawRect(at + new Vector2(size.X * 0.3f, size.Y * 0.1f), new Vector2(size.X * 0.25f, size.Y * 0.6f),
                CloudColor);
        }
        DrawRidge(0, screen, FarHills);
        DrawRidge(1, screen, NearHills);
    }

    private void DrawRidge(int ridge, Vector2 screen, Rgba color)
    {
        var columns = (int)MathF.Ceiling(screen.X / MenuBackdrop.HillStep);
        for (var c = 0; c < columns; c++)
        {
            var height = MenuBackdrop.HillHeight(ridge, c, screen);
            ui.DrawRect(new Vector2((c + 0.5f) * MenuBackdrop.HillStep, screen.Y - height * 0.5f),
                new Vector2(MenuBackdrop.HillStep + 0.5f, height), color);
        }
    }

    // Swaps the snapshot texture; a missing or broken file falls back to the sky
    private void Load(string? path)
    {
        _path = path;
        if (_texture != 0)
        {
            gl.DeleteTexture(_texture);
            _texture = 0;
        }
        if (path == null) return;
        try
        {
            using var stream = File.OpenRead(path);
            var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            _texture = TextureLoader.Upload(gl, image.Data, image.Width, image.Height);
            _imageSize = new Vector2(image.Width, image.Height);
            // Smooth when stretched over the screen: the shared upload samples nearest
            gl.BindTexture(TextureTarget.Texture2DArray, _texture);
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
        if (_texture != 0)
            gl.DeleteTexture(_texture);
    }
}
