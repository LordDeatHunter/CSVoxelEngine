using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using VoxelEngine.Data;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// The one index pattern every pooled mesh has: quad <c>q</c> is the triangles <c>4q + (0, 1, 2)</c> and
/// <c>4q + (0, 2, 3)</c>. A <see cref="ChunkGeometryPool"/> therefore uploads no indices, it draws every slice through one
/// buffer of this pattern.
/// </summary>
public static class QuadIndices
{
    public const int VerticesPerQuad = 4;
    public const int IndicesPerQuad = 6;

    /// <summary>The indices of a mesh of <paramref name="vertexCount"/> vertices.</summary>
    public static int CountFor(int vertexCount) => vertexCount / VerticesPerQuad * IndicesPerQuad;

    /// <summary>Fills <paramref name="indices"/> with the pattern from quad 0 on.</summary>
    public static void Fill(Span<uint> indices)
    {
        var start = 0u;
        for (var i = 0; i + IndicesPerQuad <= indices.Length; i += IndicesPerQuad, start += VerticesPerQuad)
        {
            var quad = indices.Slice(i, IndicesPerQuad);
            (quad[0], quad[1], quad[2]) = (start, start + 1, start + 2);
            (quad[3], quad[4], quad[5]) = (start, start + 2, start + 3);
        }
    }

    /// <summary>Appends one quad to a mesh whose next vertex is <paramref name="indexOffset"/>, and returns its four
    /// vertices to fill in before anything else is added.</summary>
    internal static Span<Vertex> AddQuad(List<Vertex> vertices, List<uint> indices, ref uint indexOffset)
    {
        var index = indices.Count;
        CollectionsMarshal.SetCount(indices, index + IndicesPerQuad);
        var quad = CollectionsMarshal.AsSpan(indices).Slice(index, IndicesPerQuad);
        (quad[0], quad[1], quad[2]) = (indexOffset, indexOffset + 1, indexOffset + 2);
        (quad[3], quad[4], quad[5]) = (indexOffset, indexOffset + 2, indexOffset + 3);
        indexOffset += VerticesPerQuad;

        var vertex = vertices.Count;
        CollectionsMarshal.SetCount(vertices, vertex + VerticesPerQuad);
        return CollectionsMarshal.AsSpan(vertices).Slice(vertex, VerticesPerQuad);
    }

    /// <summary>Whether a mesh of <paramref name="vertexCount"/> vertices is indexed by exactly the pattern.</summary>
    public static bool Match(int vertexCount, ReadOnlySpan<uint> indices)
    {
        if (vertexCount % VerticesPerQuad != 0 || indices.Length != CountFor(vertexCount)) return false;
        Span<uint> expected = stackalloc uint[IndicesPerQuad];
        Fill(expected);
        for (var i = 0; i < indices.Length; i++)
            if (indices[i] != expected[i % IndicesPerQuad] + i / IndicesPerQuad * VerticesPerQuad) return false;
        return true;
    }
}
