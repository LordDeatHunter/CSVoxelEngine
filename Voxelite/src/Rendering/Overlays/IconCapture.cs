using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic.Book;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// A thing's own picture read back as texels, for the book's ink sketch: the block's or item's icon, a mob's model as
/// its icon, or a moment's first aspect, drawn with the UI's own icon draws into a small offscreen target
/// (<see cref="InkSketch.Size"/> square, or <paramref name="size"/>) inside a UI pass and read from it. DevStudio takes its
/// entity portraits through it too. Render thread only.
/// </summary>
internal sealed class IconCapture(GL gl, UIRenderer ui, int size = InkSketch.Size) : IDisposable
{
    private uint _fbo;
    private uint _color;
    private uint _depth;

    /// <summary>The picture of <paramref name="target"/>, square RGBA with the top row first.</summary>
    internal byte[] Capture(in ScanTarget target)
    {
        EnsureTarget();
        gl.GetInteger(GetPName.DrawFramebufferBinding, out var previous);
        Span<int> viewport = stackalloc int[4];
        gl.GetInteger(GetPName.Viewport, viewport);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
        gl.Viewport(0, 0, (uint)size, (uint)size);
        gl.ClearColor(0f, 0f, 0f, 0f);
        gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        ui.BeginOffscreen(size);
        Draw(target);
        ui.EndOffscreen();

        var bottomUp = new byte[size * size * 4];
        gl.ReadPixels<byte>(0, 0, (uint)size, (uint)size, PixelFormat.Rgba, PixelType.UnsignedByte, bottomUp);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)previous);
        gl.Viewport(viewport[0], viewport[1], (uint)viewport[2], (uint)viewport[3]);

        // The canvas has its top row first and the target its bottom one
        var rgba = new byte[bottomUp.Length];
        for (var y = 0; y < size; y++)
            System.Buffer.BlockCopy(bottomUp, (size - 1 - y) * size * 4, rgba, y * size * 4, size * 4);
        return rgba;
    }

    private void Draw(in ScanTarget target)
    {
        var center = new Vector2(size * 0.5f);
        switch (target.Kind)
        {
            case ScanTargetKind.Mob:
                ui.EntityIcons.Draw(center, size - 2f, target.Name);
                break;
            case ScanTargetKind.Moment:
                if (ArcanaRegistry.Catalog.Moments.TryGetValue(target.Name, out var moment) && moment.Aspects.Count > 0
                    && ui.AspectIcons.Of(moment.Aspects[0].Aspect) is var texture and not 0)
                    ui.DrawTexture(center, new Vector2(size), texture);
                break;
            default:
                ui.DrawIdIcon(center, size - 2f, target.Id, 0f, 0f);
                break;
        }
    }

    private void EnsureTarget()
    {
        if (_fbo != 0) return;
        _color = gl.GenTexture();
        gl.BindTexture(TextureTarget.Texture2D, _color);
        gl.TexImage2D<byte>(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)size, (uint)size, 0, PixelFormat.Rgba,
            PixelType.UnsignedByte, ReadOnlySpan<byte>.Empty);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
        gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
        _depth = gl.GenRenderbuffer();
        gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, _depth);
        gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent24, (uint)size, (uint)size);
        _fbo = gl.GenFramebuffer();
        gl.GetInteger(GetPName.DrawFramebufferBinding, out var previous);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);
        gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0,
            TextureTarget.Texture2D, _color, 0);
        gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment,
            RenderbufferTarget.Renderbuffer, _depth);
        gl.BindFramebuffer(FramebufferTarget.Framebuffer, (uint)previous);
    }

    public void Dispose()
    {
        if (_fbo == 0) return;
        gl.DeleteFramebuffer(_fbo);
        gl.DeleteTexture(_color);
        gl.DeleteRenderbuffer(_depth);
        _fbo = 0;
    }
}
