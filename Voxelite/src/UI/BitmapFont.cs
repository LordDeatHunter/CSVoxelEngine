using System;
using Silk.NET.OpenGL;
using VoxelEngine.Graphics;

namespace VoxelEngine.UI;

/// <summary>
/// A TrueType font baked once into a GL atlas, for crisp screen-space text: <see cref="FontMetrics"/>' bake and CPU
/// layout, plus the atlas uploaded as a texture, so laying out text is pure CPU work and the caller turns the result
/// into one batched draw instead of a per-glyph mesh and draw call.
///
/// The atlas holds white texels with coverage in alpha, so the draw tint fully controls the
/// text color (see the ui-fragment shader). Owned and drawn by <c>UIRenderer</c>.
/// </summary>
public sealed class BitmapFont : FontMetrics, IDisposable
{
    private readonly GL _gl;
    private readonly uint _texture;
    private bool _disposed;

    /// <summary>The baked atlas; passed to the UI draw as the text texture.</summary>
    public uint Texture => _texture;

    public BitmapFont(GL gl, string path) : base(path)
    {
        _gl = gl;
        _texture = Upload(gl, TakeCoverage(), AtlasSide);
    }

    // White texels with coverage in alpha; clamped with plain linear filtering and no
    // mipmaps, so small pixel text stays smooth instead of bleeding into empty atlas space.
    private static uint Upload(GL gl, byte[] bitmap, int side)
    {
        var rgba = new byte[side * side * 4];
        for (var i = 0; i < bitmap.Length; i++)
        {
            var o = i * 4;
            rgba[o] = rgba[o + 1] = rgba[o + 2] = 255;
            rgba[o + 3] = bitmap[i];
        }

        // Every texture the shared Vertex layout samples is an array texture (see
        // TextureLoader); the glyph atlas is a single slice with its own smooth, clamped sampling
        var texture = TextureLoader.Upload(gl, rgba, side, side);
        gl.BindTexture(TextureTarget.Texture2DArray, texture);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        gl.BindTexture(TextureTarget.Texture2DArray, 0);

        return texture;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        _gl.DeleteTexture(_texture);

        GC.SuppressFinalize(this);
    }
}
