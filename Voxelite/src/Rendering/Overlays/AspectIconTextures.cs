using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Silk.NET.OpenGL;
using StbImageSharp;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>The aspects' icons (<c>assets/textures/arcana/aspects/&lt;id&gt;.png</c>) as UI textures, each loaded on
/// first use with its half-size picture and kept until <see cref="Dispose"/>. <see cref="Draw"/> is how every page
/// shows one, at the size <see cref="AspectIconLayout"/> gives it. Render thread only.</summary>
internal sealed class AspectIconTextures(GL gl, UIRenderer ui) : IDisposable
{
    private const float OpaqueCutoff = 0.5f;

    private readonly Dictionary<string, (uint Whole, uint Half)> _textures = new(StringComparer.Ordinal);

    /// <summary>The file an aspect's icon is read from.</summary>
    internal static string PathOf(ArcanaAspect aspect) => $"assets/textures/arcana/aspects/{aspect.Id}.png";

    /// <summary>The icon's own texture, 0 when the aspect has no icon file.</summary>
    internal uint Of(ArcanaAspect aspect) => TexturesOf(aspect).Whole;

    /// <summary>Draws the icon centered on <paramref name="center"/> as large as a square of <paramref name="room"/> canvas
    /// units takes it; false when the aspect has no icon file.</summary>
    internal bool Draw(ArcanaAspect aspect, Vector2 center, float room, Rgba? tint = null)
    {
        var (whole, half) = TexturesOf(aspect);
        if (whole == 0) return false;
        var rect = AspectIconLayout.Place(center, room, ui.PixelScale);
        ui.DrawTexture(rect.Center, rect.Size, AspectIconLayout.IsHalf(rect.Size.X, ui.PixelScale) ? half : whole, tint);
        return true;
    }

    private (uint Whole, uint Half) TexturesOf(ArcanaAspect aspect)
    {
        if (_textures.TryGetValue(aspect.Id, out var textures)) return textures;
        var path = PathOf(aspect);
        textures = File.Exists(path) ? Load(path) : default;
        _textures[aspect.Id] = textures;
        return textures;
    }

    // The half is filtered here, not by the sampler: its edges keep the icon's own colors and coverage
    private (uint Whole, uint Half) Load(string path)
    {
        using var stream = File.OpenRead(path);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        var half = CutoutMipmap.BuildChain(image.Data, image.Width, image.Height, OpaqueCutoff)[0];
        return (TextureLoader.Upload(gl, image.Data, image.Width, image.Height),
            TextureLoader.Upload(gl, half, image.Width / 2, image.Height / 2));
    }

    public void Dispose()
    {
        foreach (var (whole, half) in _textures.Values)
        {
            if (whole == 0) continue;
            gl.DeleteTexture(whole);
            gl.DeleteTexture(half);
        }
        _textures.Clear();
    }
}
