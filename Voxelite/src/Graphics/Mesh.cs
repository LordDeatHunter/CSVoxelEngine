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
    private readonly uint _vbo, _ebo;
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

        // Both through the array buffer target: the element one belongs to whatever vertex array is bound
        _vbo = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        _gl.BufferData<Vertex>(BufferTargetARB.ArrayBuffer, vertexDataSize, vertices, BufferUsageARB.StaticDraw);

        _ebo = _gl.GenBuffer();
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _ebo);
        _gl.BufferData<byte>(BufferTargetARB.ArrayBuffer, indexDataSize, indexBytes, BufferUsageARB.StaticDraw);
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

    /// <summary>One attribute of the shared <see cref="Vertex"/> layout. An integer one is read as a uint, a byte one that is
    /// not as 0..1.</summary>
    internal readonly record struct Attribute(uint Location, int Size, VertexAttribPointerType Type, bool Integer, uint Offset);

    /// <summary>The <see cref="Vertex"/> layout, its offsets in the order of the struct's fields.</summary>
    internal static readonly Attribute[] Attributes =
    [
        new(0, 3, VertexAttribPointerType.Float, false, 0), // position
        new(1, 4, VertexAttribPointerType.UnsignedByte, false, 12), // color
        new(2, 2, VertexAttribPointerType.Float, false, 16), // uv
        new(3, 1, VertexAttribPointerType.UnsignedByte, false, 24), // sunlight
        new(4, 1, VertexAttribPointerType.UnsignedByte, false, 25), // block light
        // Vertex.Normal and Vertex.LightTint together: face 0-2, submerged 3, biome tint 4, sway 5, block-light tint code 6-15
        new(5, 1, VertexAttribPointerType.UnsignedShort, true, 26),
        new(7, 1, VertexAttribPointerType.UnsignedShort, true, 28), // the array texture's layer
        // The baked water surface of a submerged face (Vertex.WaterSurface); programs that do not declare it ignore it
        new(8, 1, VertexAttribPointerType.UnsignedShort, true, 30),
    ];

    /// <summary>
    /// Points the currently bound vertex array at the currently bound array buffer using the
    /// shared <see cref="Vertex"/> layout. Both the VAO and its VBO must already be bound.
    /// <c>ChunkGeometryPool</c> configures its pooled VAO through this same helper, so
    /// the pool layout can never drift from the one meshes use (<see cref="MeshVertexArray"/>).
    /// </summary>
    internal static unsafe void ConfigureVertexAttribs(GL gl)
    {
        foreach (var attribute in Attributes)
        {
            if (attribute.Integer)
                gl.VertexAttribIPointer(attribute.Location, attribute.Size, (VertexAttribIType)attribute.Type, Vertex.Size, (void*)attribute.Offset);
            else
                gl.VertexAttribPointer(attribute.Location, attribute.Size, attribute.Type,
                    attribute.Type == VertexAttribPointerType.UnsignedByte, Vertex.Size, (void*)attribute.Offset);
            gl.EnableVertexAttribArray(attribute.Location);
        }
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
        MeshVertexArray.Bind(_gl, _vbo, _ebo);
        unsafe { _gl.DrawElements(PrimitiveType.Triangles, _indicesCount, _indexType, null); }
    }

    /// <summary>Draws <paramref name="count"/> instances of the mesh whose records start at
    /// <paramref name="baseInstance"/> (<c>gl_BaseInstance</c>; see <c>EntityInstanceBatch</c>).</summary>
    public void RenderInstanced(uint count, uint baseInstance)
    {
        MeshVertexArray.Bind(_gl, _vbo, _ebo);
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
        MeshVertexArray.Bind(_gl, _vbo, _ebo);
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

        GC.SuppressFinalize(this);
    }
}
