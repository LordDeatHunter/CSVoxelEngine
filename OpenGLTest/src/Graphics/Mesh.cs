using Silk.NET.OpenGL;
using System;
using System.Numerics;
using System.Runtime.InteropServices;
using VoxelEngine.Data;
using VoxelEngine.UI;

namespace VoxelEngine.Graphics;

/// <summary>
/// An indexed triangle mesh in the shared <see cref="Vertex"/> layout. See
/// <see cref="Primitives"/> for building simple shapes.
/// </summary>
public class Mesh : IDisposable
{
    private readonly GL _gl;
    private readonly uint _vao, _vbo, _ebo;
    private readonly uint _indicesCount;
    private readonly DrawElementsType _indexType;

    public Mesh(GL gl, Span<Vertex> vertices, Span<ushort> indices)
        : this(gl, vertices, MemoryMarshal.AsBytes(indices), indices.Length, DrawElementsType.UnsignedShort)
    {
    }

    /// <summary>A mesh with 32-bit indices: the chunk emitters' lists (<c>CellMesher</c>, the mining pop, a felled
    /// tree), which share the chunk build's index type.</summary>
    public Mesh(GL gl, Span<Vertex> vertices, Span<uint> indices)
        : this(gl, vertices, MemoryMarshal.AsBytes(indices), indices.Length, DrawElementsType.UnsignedInt)
    {
    }

    private Mesh(GL gl, Span<Vertex> vertices, ReadOnlySpan<byte> indexBytes, int indexCount, DrawElementsType indexType)
    {
        _gl = gl;
        _indicesCount = (uint)indexCount;
        _indexType = indexType;
        (BoundsMin, BoundsMax) = BoundsOf(vertices);
        var vertexDataSize = (nuint)(vertices.Length * Vertex.Size);
        var indexDataSize = (nuint)indexBytes.Length;

        _vao = _gl.GenVertexArray();
        _gl.BindVertexArray(_vao);

        _vbo = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, vertexDataSize, vertices, BufferUsageARB.StaticDraw);

        _ebo = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ElementArrayBuffer, _ebo);
        _gl.BufferData<byte>(BufferTargetARB.ElementArrayBuffer, indexDataSize, indexBytes, BufferUsageARB.StaticDraw);

        ConfigureVertexAttribs(_gl);

        _gl.BindVertexArray(0);
    }

    /// <summary>The smallest box holding every vertex position, in the mesh's own space (a zero box when it has
    /// none): what a draw culls with (<see cref="Frustum.MayDraw"/>).</summary>
    public Vector3 BoundsMin { get; }

    /// <summary>The far corner of <see cref="BoundsMin"/>'s box.</summary>
    public Vector3 BoundsMax { get; }

    private static (Vector3 Min, Vector3 Max) BoundsOf(Span<Vertex> vertices)
    {
        if (vertices.Length == 0) return (Vector3.Zero, Vector3.Zero);
        var min = vertices[0].Position;
        var max = min;
        for (var i = 1; i < vertices.Length; i++)
        {
            min = Vector3.Min(min, vertices[i].Position);
            max = Vector3.Max(max, vertices[i].Position);
        }
        return (min, max);
    }

    /// <summary>
    /// Points the currently bound vertex array at the currently bound array buffer using the
    /// shared <see cref="Vertex"/> layout. Both the VAO and its VBO must already be bound.
    /// <c>ChunkGeometryPool</c> configures its pooled VAO through this same helper, so
    /// the pool layout can never drift from the one meshes use.
    /// </summary>
    internal static unsafe void ConfigureVertexAttribs(GL gl)
    {
        // Offsets follow the Vertex field order: position 0, color 12, uv 16, sun 24,
        // block 25, normal bits + tint 26-27 (one ushort), layer 28,
        // water surface 30 (see Vertex for the semantics)
        gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, Vertex.Size, (void*)0);
        gl.EnableVertexAttribArray(0);

        gl.VertexAttribPointer(1, 4, VertexAttribPointerType.UnsignedByte, true, Vertex.Size, (void*)12);
        gl.EnableVertexAttribArray(1);

        gl.VertexAttribPointer(2, 2, VertexAttribPointerType.Float, false, Vertex.Size, (void*)16);
        gl.EnableVertexAttribArray(2);

        gl.VertexAttribPointer(3, 1, VertexAttribPointerType.UnsignedByte, true, Vertex.Size, (void*)24);
        gl.EnableVertexAttribArray(3);

        gl.VertexAttribPointer(4, 1, VertexAttribPointerType.UnsignedByte, true, Vertex.Size, (void*)25);
        gl.EnableVertexAttribArray(4);

        // Vertex.Normal and Vertex.LightTint read together as one integer ushort: face 0-2,
        // submerged 3, biome tint 4, sway 5, block-light tint code 6-15
        gl.VertexAttribIPointer(5, 1, VertexAttribIType.UnsignedShort, Vertex.Size, (void*)26);
        gl.EnableVertexAttribArray(5);

        // The array-texture layer is an integer attribute: no float conversion, read as uint
        gl.VertexAttribIPointer(7, 1, VertexAttribIType.UnsignedShort, Vertex.Size, (void*)28);
        gl.EnableVertexAttribArray(7);

        // The baked water surface of a submerged face (Vertex.WaterSurface), likewise an
        // integer attribute; programs that do not declare location 8 simply ignore it
        gl.VertexAttribIPointer(8, 1, VertexAttribIType.UnsignedShort, Vertex.Size, (void*)30);
        gl.EnableVertexAttribArray(8);
    }

    /// <summary>Puts new <paramref name="vertices"/> in the place of the ones the mesh was built with, as many of them. The
    /// bounds stay those of the shape it was built in.</summary>
    internal void Update(ReadOnlySpan<Vertex> vertices)
    {
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferSubData(BufferTargetARB.ArrayBuffer, 0, vertices);
    }

    public void Render()
    {
        // The VAO already captures the element buffer binding; no need to rebind the EBO
        _gl.BindVertexArray(_vao);
        unsafe { _gl.DrawElements(PrimitiveType.Triangles, _indicesCount, _indexType, null); }
    }

    /// <summary>Draws <paramref name="count"/> instances of the mesh whose records start at
    /// <paramref name="baseInstance"/> (<c>gl_BaseInstance</c>; see <c>EntityInstanceBatch</c>).</summary>
    public void RenderInstanced(uint count, uint baseInstance)
    {
        _gl.BindVertexArray(_vao);
        unsafe
        {
            _gl.DrawElementsInstancedBaseInstance(PrimitiveType.Triangles, _indicesCount, _indexType,
                null, count, baseInstance);
        }
    }

    /// <summary>Draws one instance, whose record is <paramref name="baseInstance"/>, of <paramref name="count"/> of the
    /// mesh's indices from <paramref name="first"/> on.</summary>
    internal void RenderRange(int first, int count, uint baseInstance)
    {
        _gl.BindVertexArray(_vao);
        var indexSize = _indexType == DrawElementsType.UnsignedInt ? sizeof(uint) : sizeof(ushort);
        unsafe
        {
            _gl.DrawElementsInstancedBaseInstance(PrimitiveType.Triangles, (uint)count, _indexType,
                (void*)(first * indexSize), 1, baseInstance);
        }
    }

    public void Dispose()
    {
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_ebo);
        _gl.DeleteVertexArray(_vao);

        GC.SuppressFinalize(this);
    }
}
