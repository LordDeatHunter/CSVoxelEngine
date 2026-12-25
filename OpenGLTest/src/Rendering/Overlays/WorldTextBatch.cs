using System;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;
using VoxelEngine.UI;

namespace VoxelEngine.Rendering.Overlays;

/// <summary>
/// Short texts standing in the world, always facing the camera (the damage numbers and the players' name tags) or lying
/// flat on a surface (the writing on a sign, a training dummy's number).
/// The glyphs are quads laid out from the HUD's own <see cref="BitmapFont"/> atlas (white texels, coverage in alpha),
/// so the healthbar billboard shader draws them as is: tinted per vertex, depth-tested against the terrain without
/// writing depth, and fogged with distance. Each facing text is a dark drop shadow then its face, all of a frame's in one draw,
/// in the order they were added (add far ones first). Fixed buffers, so a frame allocates nothing. Main thread only.
/// </summary>
internal sealed class WorldTextBatch : IDisposable
{
    // The drop shadow sits this many font pixels right and down of the face, like the HUD text's
    private const float ShadowOffsetPx = 1.5f;
    private const float ShadowAlpha = 0.75f;

    private readonly GL _gl;
    private readonly BitmapFont _font;
    private readonly Shader _shader;
    private readonly uint _vao, _vbo, _ebo;
    private readonly Vertex[] _verts;
    private readonly int _maxQuads;
    private readonly GlyphInstance[] _glyphs;
    // Height of a digit in the font's baked pixels at scale 1: what a text's cap height maps to
    private readonly float _digitHeightPx;
    private Vector3 _right, _up;
    private int _quads;
    private bool _disposed;

    /// <summary>Room for <paramref name="maxTexts"/> texts of <paramref name="maxGlyphs"/> glyphs each; a longer text is
    /// cut and a text too many is not drawn.</summary>
    internal WorldTextBatch(GL gl, BitmapFont font, int maxTexts, int maxGlyphs)
    {
        _gl = gl;
        _font = font;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/entity-healthbar-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/entity-healthbar-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uSprite", 0);

        _glyphs = new GlyphInstance[maxGlyphs];
        _maxQuads = maxTexts * maxGlyphs * 2;
        _verts = new Vertex[_maxQuads * 4];
        _digitHeightPx = MathF.Max(1f, font.MeasureSize("0".AsSpan(), 1f).Y);

        var indices = new ushort[_maxQuads * 6];
        UIRenderer.BuildQuadIndices(indices);

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer,
            (nuint)(_verts.Length * Vertex.Size), _verts, BufferUsageARB.DynamicDraw);
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer,
            (nuint)(indices.Length * sizeof(ushort)), indices, BufferUsageARB.StaticDraw);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);
    }

    /// <summary>A text color authored in sRGB, for the linear HDR target the texts draw into.</summary>
    internal static Rgba Face(Vector3 srgb)
    {
        var linear = ColorSpace.SrgbToLinear(srgb);
        return Rgba.FromFloat(linear.X, linear.Y, linear.Z);
    }

    /// <summary>Starts a frame's texts, facing a camera that looks along <paramref name="forward"/>.</summary>
    internal void Begin(Vector3 forward)
    {
        forward.BillboardBasis(out _right, out _up);
        _quads = 0;
    }

    /// <summary>Starts a frame of texts lying on surfaces of their own (<see cref="AddFlat"/>).</summary>
    internal void Begin() => _quads = 0;

    /// <summary>Lays one line flat on a surface facing <paramref name="normal"/> whose top points along the unit
    /// <paramref name="up"/> (a sign on a wall, or one swinging with its bearer), with no shadow: capitals
    /// <paramref name="capHeight"/> blocks tall, or smaller when the line would be wider than
    /// <paramref name="maxWidth"/>. The line stands in a row that wide centered on <paramref name="anchor"/>: in its middle
    /// for a <paramref name="side"/> of 0, against its reader's left edge for -1 and the right one for 1.</summary>
    internal void AddFlat(ReadOnlySpan<char> text, Vector3 anchor, Vector3 normal, Vector3 up, float capHeight, float maxWidth,
        float side, Rgba color, float alpha)
    {
        var n = _font.Layout(text, Vector2.Zero, 1f, _glyphs);
        if (n == 0 || _quads + n > _maxQuads) return;

        var size = _font.MeasureSize(text, 1f);
        var k = MathF.Min(capHeight / _digitHeightPx, maxWidth / MathF.Max(1f, size.X));
        _up = up;
        _right = Vector3.Cross(-normal, _up);
        var middle = anchor + _right * (side * (maxWidth - size.X * k) * 0.5f);
        var face = color.WithAlpha(alpha);
        for (var i = 0; i < n; i++)
            WriteGlyph(_quads + i, _glyphs[i], size, middle, k, face);
        _quads += n;
    }

    /// <summary>Lays one text out centered on <paramref name="anchor"/>, its digits and capitals
    /// <paramref name="capHeight"/> blocks tall: its shadow quads, then its face quads.</summary>
    internal void Add(ReadOnlySpan<char> text, Vector3 anchor, float capHeight, Rgba color, float alpha)
    {
        var n = _font.Layout(text, Vector2.Zero, 1f, _glyphs);
        if (n == 0 || _quads + n * 2 > _maxQuads) return;

        var size = _font.MeasureSize(text, 1f);
        // Blocks per baked font pixel
        var k = capHeight / _digitHeightPx;
        var shadow = new Rgba(0, 0, 0, (byte)(MathUtils.Clamp01(alpha * ShadowAlpha) * 255f + 0.5f));
        var face = color.WithAlpha(alpha);
        var shadowShift = (_right - _up) * (ShadowOffsetPx * k);

        for (var i = 0; i < n; i++)
            WriteGlyph(_quads + i, _glyphs[i], size, anchor + shadowShift, k, shadow);
        for (var i = 0; i < n; i++)
            WriteGlyph(_quads + n + i, _glyphs[i], size, anchor, k, face);
        _quads += n * 2;
    }

    /// <summary>Draws every text added since the frame's Begin. Binds the font atlas to unit 0.</summary>
    internal void Draw(Matrix4x4 viewProj, Vector3 cameraPos, Vector3 fogColor, float fogNear, float fogFar)
    {
        if (_quads == 0) return;

        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", cameraPos);
        _shader.SetUniform("uFogColor", fogColor);
        _shader.SetUniform("uFogNear", fogNear);
        _shader.SetUniform("uFogFar", fogFar);

        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, _font.Texture);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0, new ReadOnlySpan<Vertex>(_verts, 0, _quads * 4));
        unsafe
        {
            _gl.DrawElements(PrimitiveType.Triangles, (uint)(_quads * 6), DrawElementsType.UnsignedShort, null);
        }
        _gl.BindVertexArray(0);
        _gl.DepthMask(true);
    }

    // One glyph quad: the layout's pixel space (Y down from the run's top-left) centered on the anchor
    // and mapped onto the text's right/up basis, corners in the shared bottom-left, top-left,
    // top-right, bottom-right winding.
    private void WriteGlyph(int quad, GlyphInstance glyph, Vector2 runSize, Vector3 anchor, float k, Rgba color)
    {
        var center = anchor
                     + _right * ((glyph.Center.X - runSize.X * 0.5f) * k)
                     - _up * ((glyph.Center.Y - runSize.Y * 0.5f) * k);
        var halfRight = _right * (glyph.Size.X * 0.5f * k);
        var halfUp = _up * (glyph.Size.Y * 0.5f * k);
        Span<Vector2> uv = stackalloc Vector2[4];
        glyph.Uv.CornersTo(uv);
        var v = quad * 4;
        _verts[v + 0] = new Vertex(center - halfRight - halfUp, color, uv[0], 1f, 0f, Vector3.UnitY);
        _verts[v + 1] = new Vertex(center - halfRight + halfUp, color, uv[1], 1f, 0f, Vector3.UnitY);
        _verts[v + 2] = new Vertex(center + halfRight + halfUp, color, uv[2], 1f, 0f, Vector3.UnitY);
        _verts[v + 3] = new Vertex(center + halfRight - halfUp, color, uv[3], 1f, 0f, Vector3.UnitY);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}
