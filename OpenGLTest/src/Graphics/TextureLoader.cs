using System;
using System.Collections.Generic;
using Silk.NET.OpenGL;
using System.IO;
using StbImageSharp;
using VoxelEngine.Data;

namespace VoxelEngine.Graphics;

/// <summary>
/// Uploads textures for the shared <see cref="Vertex"/> layout. Every one of them is a
/// <c>TEXTURE_2D_ARRAY</c> — the block atlas with one slice per tile, everything else with a
/// single slice — so all the shaders sample one sampler type and a merged chunk quad can
/// tile its texture through the sampler's REPEAT instead of atlas arithmetic.
///
/// Color space: every loader takes an <c>srgb</c> flag. Color data sampled before the
/// tonemap (the block atlas, item meshes, skins, the sun, particle and world sprites) is
/// uploaded as <c>SRGB8_ALPHA8</c>, so the sampler decodes it to linear for lighting. Data
/// textures (the material/normal atlas) and UI-only textures (font, crosshair, HUD icons),
/// which are only ever shown after the tonemap on the gamma framebuffer, stay plain linear
/// <c>RGBA8</c>.
/// </summary>
public static class TextureLoader
{
    public static uint LoadFromFile(GL gl, string path, bool srgb = false)
    {
        using var stream = File.OpenRead(path);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        return Upload(gl, image.Data, image.Width, image.Height, srgb);
    }

    /// <summary>The same, also telling the picture's size in pixels.</summary>
    public static uint LoadFromFile(GL gl, string path, out int width, out int height)
    {
        using var stream = File.OpenRead(path);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        (width, height) = (image.Width, image.Height);
        return Upload(gl, image.Data, width, height);
    }

    /// <summary>Uploads a photograph-like picture that is drawn at any size: smoothed, where every sprite samples nearest.</summary>
    public static uint UploadSmooth(GL gl, byte[] rgba, int width, int height)
    {
        var texture = Upload(gl, rgba, width, height);
        gl.BindTexture(TextureTarget.Texture2DArray, texture);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
        gl.BindTexture(TextureTarget.Texture2DArray, 0);
        return texture;
    }

    /// <summary>Uploads a top-first RGBA buffer as a single-slice array texture, with the same
    /// sampling state every world/UI texture shares (nearest filtering, mipmapped).</summary>
    public static uint Upload(GL gl, byte[] rgba, int width, int height, bool srgb = false) =>
        UploadArray(gl, [rgba], width, height, srgb: srgb);

    /// <summary>
    /// Uploads a grid spritesheet as one slice per frame (row-major from the top-left), so each
    /// frame mipmaps in isolation instead of bleeding into its neighbors. Every failure names
    /// <paramref name="path"/>, like the content errors in <c>ContentRegistry</c>.
    /// </summary>
    public static uint LoadSpritesheet(GL gl, string path, int cols, int rows, int frames, bool srgb = false)
    {
        using var stream = File.OpenRead(path);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        if (cols < 1 || rows < 1 || frames < 1 || frames > cols * rows)
            throw new InvalidOperationException(
                $"Item '{path}' has a {cols}x{rows} spritesheet using {frames} frames; expected 1..{cols * rows} frames of a positive grid.");
        if (image.Width % cols != 0 || image.Height % rows != 0)
            throw new InvalidOperationException(
                $"Item '{path}' is {image.Width}x{image.Height} but its spritesheet is {cols}x{rows}: cells must divide the texture evenly.");

        var layers = new byte[frames][];
        for (var f = 0; f < frames; f++)
            layers[f] = CropFrame(image.Data, image.Width, image.Height, cols, rows, f);
        return UploadArray(gl, layers, image.Width / cols, image.Height / rows, srgb: srgb);
    }

    /// <summary>Uploads every cell of a grid sheet as a texture of its own, row-major from the top-left, for icons that are
    /// drawn one at a time.</summary>
    public static uint[] LoadCells(GL gl, string path, int cols, int rows)
    {
        using var stream = File.OpenRead(path);
        var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
        if (image.Width % cols != 0 || image.Height % rows != 0)
            throw new InvalidOperationException($"Sheet '{path}' is {image.Width}x{image.Height}, which {cols}x{rows} cells do not divide evenly.");
        var cells = new uint[cols * rows];
        for (var i = 0; i < cells.Length; i++)
            cells[i] = Upload(gl, CropFrame(image.Data, image.Width, image.Height, cols, rows, i), image.Width / cols,
                image.Height / rows);
        return cells;
    }

    /// <summary>
    /// Copies one row-major cell out of a top-first RGBA buffer: the same crop the UI sheet
    /// split and the item-drop fallback below share.
    /// </summary>
    public static byte[] CropFrame(byte[] rgba, int width, int height, int cols, int rows, int frame)
    {
        var cellWidth = width / cols;
        var cellHeight = height / rows;
        var col = frame % cols;
        var row = frame / cols;
        var cell = new byte[cellWidth * cellHeight * 4];
        for (var y = 0; y < cellHeight; y++)
        {
            var src = ((row * cellHeight + y) * width + col * cellWidth) * 4;
            System.Buffer.BlockCopy(rgba, src, cell, y * cellWidth * 4, cellWidth * 4);
        }
        return cell;
    }

    /// <summary>
    /// Uploads one array texture with a slice per entry of <paramref name="layers"/> (each a
    /// top-first RGBA buffer of <paramref name="width"/> × <paramref name="height"/>), slice
    /// <c>i</c> being <c>layers[i]</c>. Mipmaps are generated per slice, so neighboring tiles
    /// never bleed into each other at any level.
    ///
    /// With <paramref name="sampleMips"/> false (every sprite, the font, the UI) minification
    /// stays plain <c>Nearest</c>, so the generated chain is never read. The block and material
    /// atlases pass true: minification picks the nearest texel from the two nearest levels and
    /// blends them (<c>NearestMipmapLinear</c>) with anisotropic filtering on top, which stops
    /// distant ground from sparkling while magnification stays <c>Nearest</c> and close blocks
    /// keep their crisp pixels.
    ///
    /// With <paramref name="srgb"/> true the internal format is <c>SRGB8_ALPHA8</c> (color
    /// sampled before the tonemap, decoded to linear by the sampler; alpha stays linear);
    /// otherwise plain <c>RGBA8</c> (data and UI-only textures). Mipmap generation works on both.
    /// </summary>
    public static uint UploadArray(GL gl, IReadOnlyList<byte[]> layers, int width, int height, bool sampleMips = false, bool srgb = false)
    {
        if (layers.Count == 0)
            throw new ArgumentException("An array texture needs at least one slice.", nameof(layers));

        var sliceBytes = width * height * 4;
        var all = new byte[sliceBytes * layers.Count];
        for (var i = 0; i < layers.Count; i++)
        {
            if (layers[i].Length < sliceBytes)
                throw new ArgumentException($"Slice {i} holds {layers[i].Length} bytes; expected {sliceBytes}.", nameof(layers));
            System.Buffer.BlockCopy(layers[i], 0, all, i * sliceBytes, sliceBytes);
        }

        var tex = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2DArray, tex);

        unsafe
        {
            fixed (byte* ptr = all)
            {
                gl.TexImage3D(TextureTarget.Texture2DArray,
                    level: 0,
                    internalformat: srgb ? (int)InternalFormat.Srgb8Alpha8 : (int)InternalFormat.Rgba,
                    (uint)width,
                    (uint)height,
                    (uint)layers.Count,
                    border: 0,
                    format: PixelFormat.Rgba,
                    type: PixelType.UnsignedByte,
                    pixels: ptr);
            }
        }

        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)GLEnum.Repeat);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)GLEnum.Repeat);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter,
            sampleMips ? (int)GLEnum.NearestMipmapLinear : (int)GLEnum.Nearest);
        gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)GLEnum.Nearest);
        if (sampleMips)
        {
            // Core since GL 4.6, so no extension check; clamp to what the driver supports.
            gl.GetFloat(GLEnum.MaxTextureMaxAnisotropy, out float maxAniso);
            gl.TexParameter(TextureTarget.Texture2DArray, (TextureParameterName)GLEnum.TextureMaxAnisotropy,
                MathF.Min(LightingConfig.AtlasAnisotropy, maxAniso));
        }

        gl.GenerateMipmap(TextureTarget.Texture2DArray);
        gl.BindTexture(TextureTarget.Texture2DArray, 0);

        return tex;
    }
}
