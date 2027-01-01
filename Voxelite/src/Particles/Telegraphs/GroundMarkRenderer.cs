using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Particles.Telegraphs;

/// <summary>
/// Draws <see cref="GroundMark"/>s as translucent decals over the ground (the geometry from
/// <see cref="GroundMarkMesh.Build"/>, the wash, fill and rim from <c>ground-mark-fragment.glsl</c>). Alpha-blended with
/// the depth tested but never written, back faces kept (a mark is seen from above or below alike) and a polygon offset
/// pulling it onto the faces it lies on. Binds no texture. Main thread only.
/// </summary>
public sealed class GroundMarkRenderer : IDisposable
{
    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly Vertex[] _verts = new Vertex[GroundMarkMesh.MaxVertices];
    private bool _disposed;

    public GroundMarkRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/world-ribbon-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/ground-mark-fragment.glsl"));

        var indices = new ushort[GroundMarkMesh.MaxQuads * 6];
        for (var i = 0; i < GroundMarkMesh.MaxQuads; i++)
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
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer,
            (nuint)(_verts.Length * Vertex.Size), _verts, BufferUsageARB.DynamicDraw);
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer,
            (nuint)(indices.Length * sizeof(ushort)), indices, BufferUsageARB.StaticDraw);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);

        // Shader.SetUniform writes to the bound program, so bind it before the constant uniforms
        _shader.Use();
        _shader.SetUniform("uWash", JuiceConfig.GroundMarkWash);
        _shader.SetUniform("uFill", JuiceConfig.GroundMarkFill);
        _shader.SetUniform("uRim", JuiceConfig.GroundMarkRim);
        _shader.SetUniform("uRimWidth", JuiceConfig.GroundMarkRimWidth);
        _shader.SetUniform("uFadeNear", JuiceConfig.GroundMarkFadeNear);
        _shader.SetUniform("uFadeFar", JuiceConfig.GroundMarkFadeFar);
    }

    /// <summary>Draws every mark; restores the blend function, depth mask, cull and polygon offset state it changes.</summary>
    public void Render(IReadOnlyList<GroundMark> marks, in Matrix4x4 viewProj, Vector3 cameraPos, float time)
    {
        var count = GroundMarkMesh.Build(marks, _verts);
        if (count == 0) return;

        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", cameraPos);
        _shader.SetUniform("uTime", time);

        var cull = _gl.IsEnabled(EnableCap.CullFace);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(false);
        _gl.Enable(EnableCap.PolygonOffsetFill);
        _gl.PolygonOffset(-2f, -2f);

        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0, new ReadOnlySpan<Vertex>(_verts, 0, count));
        unsafe
        {
            _gl.DrawElements(PrimitiveType.Triangles, (uint)(count / 4 * 6), DrawElementsType.UnsignedShort, null);
        }
        _gl.BindVertexArray(0);

        _gl.Disable(EnableCap.PolygonOffsetFill);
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
