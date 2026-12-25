using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Effects.Tower;

/// <summary>
/// Draws the light of a tower's end (<see cref="TowerBeam"/>) as one batch of additive quads shaded by
/// <c>tower-beam-fragment.glsl</c>. It goes before the translucent pass: the forcefield writes depth, so light drawn after
/// it would be hidden inside its own dome. The depth is tested but never written. The caller turns the glow buffer's writes
/// on around it. Main thread only.
/// </summary>
internal sealed class TowerBeamRenderer : IDisposable
{
    private const int VerticesPerQuad = 4;
    private const int IndicesPerQuad = 6;

    private readonly GL _gl;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly List<Vertex> _vertices = new(TowerBeam.MaxQuads * VerticesPerQuad);

    internal TowerBeamRenderer(GL gl)
    {
        _gl = gl;
        _shader = new Shader(gl, FileUtils.ReadFile("assets/shaders/world-ribbon-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/tower-beam-fragment.glsl"));

        var indices = new ushort[TowerBeam.MaxQuads * IndicesPerQuad];
        ReadOnlySpan<ushort> corners = [0, 1, 2, 0, 2, 3];
        for (var i = 0; i < indices.Length; i++)
            indices[i] = (ushort)(i / IndicesPerQuad * VerticesPerQuad + corners[i % IndicesPerQuad]);

        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, (nuint)(TowerBeam.MaxQuads * VerticesPerQuad * Vertex.Size),
            new Vertex[TowerBeam.MaxQuads * VerticesPerQuad], BufferUsageARB.DynamicDraw);
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        gl.BufferData<ushort>(BufferTargetARB.ElementArrayBuffer, (nuint)(indices.Length * sizeof(ushort)), indices,
            BufferUsageARB.StaticDraw);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);

        // Shader.SetUniform writes to the bound program, so bind it before the constant uniforms
        _shader.Use();
        _shader.SetUniform("uTexels", TowerSceneConfig.BeamTexelsPerBlock);
        _shader.SetUniform("uRows", MathF.Round(2f * TowerSceneConfig.BeamHalfWidthBlocks * TowerSceneConfig.BeamTexelsPerBlock));
    }

    /// <summary>Draws the light of every tower that is <paramref name="showing"/>, faded out between
    /// <paramref name="fadeNear"/> and <paramref name="fadeFar"/> blocks; restores the blend function, depth mask and cull
    /// state it changes.</summary>
    internal void Render(IReadOnlyList<TowerShow> showing, in Matrix4x4 viewProj, Vector3 camera, float time, float fadeNear,
        float fadeFar)
    {
        if (showing.Count == 0) return;

        var cull = _gl.IsEnabled(EnableCap.CullFace);
        _gl.Disable(EnableCap.CullFace);
        _gl.Enable(EnableCap.Blend);
        _gl.DepthMask(false);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.One);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", camera);
        _shader.SetUniform("uTime", time);
        _shader.SetUniform("uFadeNear", fadeNear);
        _shader.SetUniform("uFadeFar", fadeFar);

        foreach (var show in showing)
        {
            _vertices.Clear();
            TowerBeam.Build(show.Dome, show.Seconds, camera, _vertices);
            if (_vertices.Count == 0) continue;
            _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0, CollectionsMarshal.AsSpan(_vertices));
            unsafe
            {
                _gl.DrawElements(PrimitiveType.Triangles, (uint)(_vertices.Count / VerticesPerQuad * IndicesPerQuad),
                    DrawElementsType.UnsignedShort, null);
            }
        }

        _gl.BindVertexArray(0);
        _gl.BlendFunc(BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha);
        _gl.DepthMask(true);
        if (cull) _gl.Enable(EnableCap.CullFace);
    }

    public void Dispose()
    {
        _shader.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}
