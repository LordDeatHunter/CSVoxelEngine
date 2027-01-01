using System;
using System.Numerics;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using VoxelEngine.Effects.Post;

namespace VoxelEngine.Rendering.ScreenSpace;

/// <summary>
/// Bloom: blurs the glow buffer (<see cref="RenderTargets.GlowTex"/>, written only by emissive
/// texels) down a mip chain and adds it back onto the HDR scene color. The chain is the dual
/// filter of <see cref="Bloom"/>: a 13-tap downsample (bloom-down-fragment.glsl, Karis-weighted
/// on the first step) from the glow buffer into mip 0 at half resolution and on down, then a
/// 9-tap tent upsample (bloom-up-fragment.glsl) added (One, One) back up the chain, the last step
/// straight into the caller's color-only scene framebuffer at <see cref="Bloom.CompositeWeight"/>.
/// The mips are <c>R11F_G11F_B10F</c> and are rebuilt with the viewport. It binds its source
/// textures on unit 0 behind the texture-unit cache's back, so the caller invalidates the cache
/// afterwards; it owns its blend and depth state and puts the world's back on the way out.
/// </summary>
public sealed class BloomRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _down;
    private readonly Shader _up;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _fbo;
    // Whether the first step wrote any glow, this frame's and the last one's in turn. The last one's decides whether the
    // rest of the chain runs: asking this frame's would drain the GPU (0.02 ms), and a halo one frame late is not seen
    private readonly uint[] _glows = new uint[2];
    private int _glow;
    private bool _asked;
    private uint[] _mips = [];
    private Vector2D<int>[] _mipSizes = [];
    private Vector2D<int> _builtFor;
    private bool _disposed;

    private static readonly float[] _black = [0f, 0f, 0f, 1f];

    public BloomRenderer(GL gl)
    {
        _gl = gl;
        _down = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/rays-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/bloom-down-fragment.glsl"));
        _down.Use();
        _down.SetUniform("uSource", 0);
        _up = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/rays-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/bloom-up-fragment.glsl"));
        _up.Use();
        _up.SetUniform("uSource", 0);
        _up.SetUniform("uRadius", PostProcessConfig.BloomUpsampleRadius);

        // One triangle covering NDC, like the post pass
        Span<float> vertices = [-1f, -1f, 3f, -1f, -1f, 3f];
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<float>(BufferTargetARB.ArrayBuffer, vertices, BufferUsageARB.StaticDraw);
        unsafe
        {
            gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, 2 * sizeof(float), (void*)0);
        }
        gl.EnableVertexAttribArray(0);
        gl.BindVertexArray(0);

        gl.CreateFramebuffers(1, out _fbo);
        gl.CreateQueries(QueryTarget.AnySamplesPassed, _glows);
    }

    /// <summary>
    /// Runs the chain from <paramref name="glowTex"/> and adds it onto <paramref name="sceneFbo"/>
    /// (the color-only HDR framebuffer) at <paramref name="viewport"/> with the setting's
    /// <paramref name="strength"/>. Does nothing for zero strength or a viewport too small for a mip, and the GPU skips
    /// everything after the first step while no texel glowed in the last frame.
    /// Leaves <paramref name="sceneFbo"/> bound.
    /// </summary>
    public void Render(uint glowTex, uint sceneFbo, Vector2D<int> viewport, float strength)
    {
        EnsureMips(viewport);
        var weight = Bloom.CompositeWeight(strength, _mips.Length);
        if (weight <= 0f) return;

        _gl.Disable(EnableCap.DepthTest);
        _gl.DepthMask(false);
        _gl.Disable(EnableCap.Blend);
        _gl.BindVertexArray(_vao);
        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, _fbo);

        // Down: glow buffer -> mip 0 -> ... -> mip n-1
        _down.Use();
        var source = glowTex;
        var sourceSize = viewport;
        for (var i = 0; i < _mips.Length; i++)
        {
            DrawInto(_mips[i], _mipSizes[i]);
            if (i == 0)
            {
                _gl.ClearNamedFramebuffer(_fbo, GLEnum.Color, 0, _black);
                _gl.BeginQuery(QueryTarget.AnySamplesPassed, _glows[_glow]);
            }

            _gl.BindTextureUnit(0, source);
            _down.SetUniform("uSourceTexel", new Vector2(1f / sourceSize.X, 1f / sourceSize.Y));
            _down.SetUniform("uKaris", i == 0 ? 1 : 0);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
            if (i == 0)
            {
                _gl.EndQuery(QueryTarget.AnySamplesPassed);
                if (_asked) _gl.BeginConditionalRender(_glows[1 - _glow], ConditionalRenderMode.NoWait);
            }

            source = _mips[i];
            sourceSize = _mipSizes[i];
        }

        // Up: each level's tent added onto the next larger, the last onto the scene
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.One, BlendingFactor.One);
        _up.Use();
        _up.SetUniform("uScale", 1f);
        for (var i = _mips.Length - 1; i > 0; i--)
        {
            DrawInto(_mips[i - 1], _mipSizes[i - 1]);
            _gl.BindTextureUnit(0, _mips[i]);
            _up.SetUniform("uSourceTexel", new Vector2(1f / _mipSizes[i].X, 1f / _mipSizes[i].Y));
            _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        }

        _gl.BindFramebuffer(FramebufferTarget.Framebuffer, sceneFbo);
        _gl.Viewport(0, 0, (uint)viewport.X, (uint)viewport.Y);
        _gl.BindTextureUnit(0, _mips[0]);
        _up.SetUniform("uSourceTexel", new Vector2(1f / _mipSizes[0].X, 1f / _mipSizes[0].Y));
        _up.SetUniform("uScale", weight);
        _gl.DrawArrays(PrimitiveType.Triangles, 0, 3);
        if (_asked) _gl.EndConditionalRender();
        _asked = true;
        _glow = 1 - _glow;

        _gl.BindTextureUnit(0, 0);
        _gl.BindVertexArray(0);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(true);
        _gl.Enable(EnableCap.DepthTest);
    }

    private void DrawInto(uint texture, Vector2D<int> size)
    {
        _gl.NamedFramebufferTexture(_fbo, FramebufferAttachment.ColorAttachment0, texture, 0);
        _gl.Viewport(0, 0, (uint)size.X, (uint)size.Y);
    }

    private void EnsureMips(Vector2D<int> viewport)
    {
        if (_builtFor == viewport) return;
        DeleteMips();
        _builtFor = viewport;
        var count = Bloom.MipCount(viewport.X, viewport.Y, PostProcessConfig.BloomMaxMips, PostProcessConfig.BloomMinMipPixels);
        _mips = new uint[count];
        _mipSizes = new Vector2D<int>[count];
        for (var i = 0; i < count; i++)
        {
            var (w, h) = Bloom.MipSize(viewport.X, viewport.Y, i);
            _mipSizes[i] = new Vector2D<int>(w, h);
            _gl.CreateTextures(TextureTarget.Texture2D, 1, out uint tex);
            _gl.TextureStorage2D(tex, 1, SizedInternalFormat.R11fG11fB10f, (uint)w, (uint)h);
            _gl.TextureParameter(tex, TextureParameterName.TextureMinFilter, (int)GLEnum.Linear);
            _gl.TextureParameter(tex, TextureParameterName.TextureMagFilter, (int)GLEnum.Linear);
            _gl.TextureParameter(tex, TextureParameterName.TextureWrapS, (int)GLEnum.ClampToEdge);
            _gl.TextureParameter(tex, TextureParameterName.TextureWrapT, (int)GLEnum.ClampToEdge);
            _mips[i] = tex;
        }
    }

    private void DeleteMips()
    {
        foreach (var tex in _mips) _gl.DeleteTexture(tex);
        _mips = [];
        _mipSizes = [];
        _builtFor = default;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        DeleteMips();
        _down.Dispose();
        _up.Dispose();
        _gl.DeleteFramebuffer(_fbo);
        _gl.DeleteQueries(_glows);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
