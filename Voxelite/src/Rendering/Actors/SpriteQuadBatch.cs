using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Silk.NET.OpenGL;
using VoxelEngine.Data;
using VoxelEngine.Graphics;

namespace VoxelEngine.Rendering.Actors;

/// <summary>
/// A batch of dynamic world-space quads drawn with the bubble program: an array sprite, a per-vertex layer and tint,
/// alpha discard, fog, unlit. A pass adds its quads each frame (<see cref="Quad"/>) and draws them in one call with
/// its own array texture (<see cref="Flush"/>). Owns the program and the buffers. With no owner (DevStudio, which has no
/// render manager) it draws without fog. Render thread only.
/// </summary>
internal sealed class SpriteQuadBatch : IDisposable
{
    private readonly GL _gl;
    // Past anything a scene without an owner shows: no fog
    private const float NoFog = 1e6f;

    private readonly RenderManager? _owner;
    private readonly Shader _shader;
    private readonly uint _vao;
    private readonly uint _vbo;
    private readonly uint _ebo;
    private readonly List<Vertex> _vertices = new(1024);
    private readonly List<uint> _indices = new(1536);
    private int _vertexCapacity;
    private int _indexCapacity;

    internal SpriteQuadBatch(GL gl, RenderManager? owner)
    {
        _gl = gl;
        _owner = owner;
        _shader = new Shader(gl,
            FileUtils.ReadFile("assets/shaders/bubble-particle-vertex.glsl"),
            FileUtils.ReadFile("assets/shaders/bubble-particle-fragment.glsl"));
        _shader.Use();
        _shader.SetUniform("uSprite", 0);
        _vao = gl.GenVertexArray();
        gl.BindVertexArray(_vao);
        _vbo = gl.GenBuffer();
        _ebo = gl.GenBuffer();
        gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        Mesh.ConfigureVertexAttribs(gl);
        gl.BindVertexArray(0);
    }

    /// <summary>Drops the quads added so far.</summary>
    internal void Clear()
    {
        _vertices.Clear();
        _indices.Clear();
    }

    /// <summary>Adds the quad a-b-c-d (in <paramref name="m"/>'s space), seen from both sides.</summary>
    internal void Quad(in Matrix4x4 m, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc,
        Vector2 ud, Rgba color, ushort layer)
    {
        var start = (uint)_vertices.Count;
        _vertices.Add(new Vertex(Vector3.Transform(a, m), color, ua, layer));
        _vertices.Add(new Vertex(Vector3.Transform(b, m), color, ub, layer));
        _vertices.Add(new Vertex(Vector3.Transform(c, m), color, uc, layer));
        _vertices.Add(new Vertex(Vector3.Transform(d, m), color, ud, layer));
        _indices.AddRange([start, start + 1, start + 2, start, start + 2, start + 3,
            start, start + 2, start + 1, start, start + 3, start + 2]);
    }

    /// <summary>Draws the added quads with <paramref name="arrayTexture"/> and drops them.</summary>
    internal void Flush(in Matrix4x4 viewProj, Vector3 eye, uint arrayTexture)
    {
        if (_indices.Count == 0) return;
        _shader.Use();
        _shader.SetUniform("uVP", viewProj);
        _shader.SetUniform("uCameraPos", eye);
        var lighting = _owner?.Lighting;
        _shader.SetUniform("uFogColor", lighting?.FogColor ?? Vector3.Zero);
        _shader.SetUniform("uFogNear", lighting?.FogNear ?? NoFog);
        _shader.SetUniform("uFogFar", lighting?.FogFar ?? NoFog * 2f);
        _gl.ActiveTexture(TextureUnit.Texture0);
        _gl.BindTexture(TextureTarget.Texture2DArray, arrayTexture);
        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        var vertices = CollectionsMarshal.AsSpan(_vertices);
        var indices = CollectionsMarshal.AsSpan(_indices);
        if (vertices.Length > _vertexCapacity)
        {
            _vertexCapacity = vertices.Length * 2;
            _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_vertexCapacity * Vertex.Size), ReadOnlySpan<Vertex>.Empty,
                BufferUsageARB.DynamicDraw);
        }
        if (indices.Length > _indexCapacity)
        {
            _indexCapacity = indices.Length * 2;
            _gl.BufferData(BufferTargetARB.ElementArrayBuffer, (nuint)(_indexCapacity * sizeof(uint)), ReadOnlySpan<uint>.Empty,
                BufferUsageARB.DynamicDraw);
        }
        _gl.BufferSubData<Vertex>(BufferTargetARB.ArrayBuffer, 0, vertices);
        _gl.BufferSubData<uint>(BufferTargetARB.ElementArrayBuffer, 0, indices);
        unsafe
        {
            _gl.DrawElements(PrimitiveType.Triangles, (uint)indices.Length, DrawElementsType.UnsignedInt, null);
        }
        _gl.BindVertexArray(0);
        _owner?.Units.InvalidateTextureUnits();
        Clear();
    }

    public void Dispose()
    {
        _shader.Dispose();
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);
    }
}
