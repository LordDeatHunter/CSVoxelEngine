using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Magic.Beams;

/// <summary>
/// Draws every <see cref="SpellBeam"/> as an additive laser ribbon (<see cref="SpellBeamRibbon"/>, shaded by
/// <c>spell-beam-fragment.glsl</c>): each beam is its own draw, since its element's glow (<see cref="SpellBeam.Glow"/>)
/// decides how much of it the bloom picks up. Additive light needs no sort; the depth is tested but never written and
/// back faces are kept. Binds no texture. The caller turns the glow buffer's writes on around it. Main thread only.
/// </summary>
public sealed class SpellBeamRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly Vertex[] _verts = new Vertex[SpellBeamRibbon.VerticesPerBeam];
    private bool _disposed;

    public SpellBeamRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/world-ribbon-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/spell-beam-fragment.glsl"));

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer,
            (nuint)(_verts.Length * Vertex.Size), _verts, BufferUsageARB.DynamicDraw);
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        ushort[] indices = [0, 1, 2, 0, 2, 3];
        gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer,
            (nuint)(indices.Length * sizeof(ushort)), indices, BufferUsageARB.StaticDraw);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);

        // Shader.SetUniform writes to the bound program, so bind it before the constant uniforms
        _shader.Use();
        _shader.SetUniform("uCoreWidth", SpellConfig.BeamCoreWidth);
    }

    /// <summary>Draws every beam as seen from <paramref name="cameraPos"/>, faded out between
    /// <paramref name="fadeNear"/> and <paramref name="fadeFar"/> blocks; restores the blend function, depth mask and
    /// cull state it changes.</summary>
    public void Render(IReadOnlyList<SpellBeam> beams, in Matrix4x4 viewProj, Vector3 cameraPos, float time,
        float fadeNear, float fadeFar)
    {
        if (beams.Count == 0) return;
        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", cameraPos);
        _shader.SetUniform("uTime", time);
        _shader.SetUniform("uFadeNear", fadeNear);
        _shader.SetUniform("uFadeFar", fadeFar);

        var cull = _gl.IsEnabled(EnableCap.CullFace);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.DepthMask(false);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        foreach (var beam in beams)
        {
            if (SpellBeamRibbon.Build(beam, cameraPos, _verts, 0) == 0) continue;
            _shader.SetUniform("uGlow", beam.Glow);
            _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0, new ReadOnlySpan<Vertex>(_verts));
            unsafe
            {
                _gl.DrawElements(PrimitiveType.Triangles, 6, DrawElementsType.UnsignedShort, null);
            }
        }
        _gl.BindVertexArray(0);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(true);
        if (cull) _gl.Enable(EnableCap.CullFace);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _shader.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
        GC.SuppressFinalize(this);
    }
}
