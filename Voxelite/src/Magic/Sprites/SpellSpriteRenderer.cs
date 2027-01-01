using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Magic.Sprites;

/// <summary>
/// Draws sprites (<see cref="SpellSprite"/>: a spell's flying body, a stream's puffs, a landing, a shape's quads, a
/// sprite particle) as quads of a family of animated strips (<see cref="ISpriteStrips"/>: the arcana effect strips or the
/// sprite particles'), camera-facing unless the sprite gives its own edges, all frames of which are the layers of one
/// texture array. Two calls a frame: the solid strips with alpha blending, back to front (those that glow,
/// <see cref="SpellStrip.Glows"/>, light the glow buffer as well), and the light ones additively into the color and
/// glow buffers. Main thread only.
/// </summary>
public sealed class SpellSpriteRenderer : IDisposable
{
    private const int MaxSprites = 768;
    private const float Glow = 0.6f;

    private static readonly (float X, float Y)[] CornerSigns = [(-1f, -1f), (-1f, 1f), (1f, 1f), (1f, -1f)];

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly ISpriteStrips _strips;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly uint _texture;
    private readonly Vertex[] _verts = new Vertex[MaxSprites * 4];
    private readonly float[] _depths = new float[MaxSprites];
    private readonly int[] _order = new int[MaxSprites];
    private readonly (SpellSprite Sprite, int Layer, float Size, bool Glows)[] _picked =
        new (SpellSprite, int, float, bool)[MaxSprites];
    private bool _disposed;

    public SpellSpriteRenderer(GL gl, ISpriteStrips strips)
    {
        _gl = gl;
        _strips = strips;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/bubble-particle-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/spell-sprite-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uSprite", 0);
        _texture = _strips.Layers.Count == 0
            ? 0
            : TextureLoader.UploadArray(gl, _strips.Layers, SpriteStripLayers.FrameSize, SpriteStripLayers.FrameSize, srgb: true);

        var indices = new ushort[MaxSprites * 6];
        for (var i = 0; i < MaxSprites; i++)
        {
            var v = (ushort)(i * 4);
            var o = i * 6;
            indices[o + 0] = v;
            indices[o + 1] = (ushort)(v + 1);
            indices[o + 2] = (ushort)(v + 2);
            indices[o + 3] = v;
            indices[o + 4] = (ushort)(v + 2);
            indices[o + 5] = (ushort)(v + 3);
        }

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, (nuint)(_verts.Length * Vertex.Size), _verts,
            BufferUsageARB.DynamicDraw);
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer, (nuint)(indices.Length * sizeof(ushort)), indices,
            BufferUsageARB.StaticDraw);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);
    }

    /// <summary>
    /// Draws the sprites of <paramref name="sprites"/> whose strip is <paramref name="additive"/> or not: the solid
    /// ones blended back to front and fogged, the light ones added and faded with the fog. <paramref name="throughWalls"/>
    /// draws them over whatever stands in front (an echo ping's marks).
    /// </summary>
    public void Render(IReadOnlyList<SpellSprite> sprites, bool additive, Matrix4x4 viewProj, Vector3 cameraPos,
        Vector3 forward, Vector3 fogColor, float fogNear, float fogFar, bool throughWalls = false)
    {
        if (_texture == 0) return;
        var count = 0;
        foreach (var sprite in sprites)
        {
            if (count >= MaxSprites) break;
            var strip = _strips.StripOf(sprite);
            if (strip.Additive != additive || strip.LayerAt(sprite.Age) is var layer && layer < 0) continue;
            // An end right at the camera (the staff in the first-person hand) never fills the view
            var distance = Vector3.Distance(sprite.Position, cameraPos);
            _picked[count] = (sprite, layer, MathF.Min(sprite.Size, MathF.Max(distance * 0.6f, 0.02f)), strip.Glows);
            _depths[count] = distance;
            _order[count] = count;
            count++;
        }
        if (count == 0) return;
        if (!additive) Array.Sort(_depths, _order, 0, count);

        forward.BillboardBasis(out var right, out var up);
        for (var slot = 0; slot < count; slot++)
        {
            var (sprite, layer, size, glows) = _picked[_order[count - 1 - slot]];
            var half = size * 0.5f;
            var tint = sprite.TintSrgb;
            var (across, along) = Edges(sprite, half, right, up, cameraPos);
            for (var c = 0; c < 4; c++)
            {
                var (sx, sy) = CornerSigns[c];
                _verts[slot * 4 + c] = new Vertex(sprite.Position + across * sx + along * sy,
                    ToByte(tint.X), ToByte(tint.Y), ToByte(tint.Z), ToByte(sprite.Alpha),
                    new Vector2(sx * 0.5f + 0.5f, 0.5f - sy * 0.5f), (ushort)layer, sun: glows ? 1f : 0f);
            }
        }

        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", cameraPos);
        _shader.SetUniform("uFogColor", fogColor);
        _shader.SetUniform("uFogNear", fogNear);
        _shader.SetUniform("uFogFar", fogFar);
        _shader.SetUniform("uAdditive", additive ? 1 : 0);
        _shader.SetUniform("uGlow", Glow);

        var cull = _gl.IsEnabled(EnableCap.CullFace);
        _gl.Disable(EnableCap.CullFace);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, _texture);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, additive ? BlendingFactor.One : BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        if (throughWalls) _gl.Disable(EnableCap.DepthTest);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0, new ReadOnlySpan<Vertex>(_verts, 0, count * 4));
        unsafe
        {
            _gl.DrawElements(PrimitiveType.Triangles, (uint)(count * 6), DrawElementsType.UnsignedShort, null);
        }
        _gl.BindVertexArray(0);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(true);
        if (throughWalls) _gl.Enable(EnableCap.DepthTest);
        if (cull) _gl.Enable(EnableCap.CullFace);
    }

    // The quad's two half edges: toward the camera for a plain sprite, along its axis and turned about it to face the
    // camera for one with an axis, and fixed for one with a side as well
    private static (Vector3 Across, Vector3 Along) Edges(in SpellSprite sprite, float half, Vector3 right, Vector3 up,
        Vector3 cameraPos)
    {
        if (sprite.Axis == Vector3.Zero) return (right * half, up * half);
        if (sprite.Side != Vector3.Zero) return (sprite.Side, sprite.Axis);
        var across = Vector3.Cross(sprite.Axis, cameraPos - sprite.Position);
        // Seen end on, an axis has no side to show: any one across it will do
        if (across.LengthSquared() < 1e-10f) across = Vector3.Cross(sprite.Axis, up);
        return (across.NormalizeSafeOr(right) * half, sprite.Axis);
    }

    private static byte ToByte(float unit) => (byte)(MathUtils.Clamp01(unit) * 255f + 0.5f);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        if (_texture != 0) _gl.DeleteTexture(_texture);
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
