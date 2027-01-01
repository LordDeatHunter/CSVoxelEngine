using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Rendering.Geometry;

/// <summary>
/// The blocks a shown structure still wants as one piece of geometry, made by the chunk mesher itself
/// (<see cref="CellBatchMesher"/>): the tiles, shapes and tint the blocks will have once placed, and no face between two
/// of them. GL-free, built on a worker.
/// </summary>
internal static class GhostBlockGeometry
{
    /// <summary>Meshes <paramref name="cells"/> about <paramref name="origin"/>, tinted by <paramref name="columns"/>.</summary>
    internal static (List<Vertex> Vertices, List<uint> Indices) Build(IReadOnlyList<TreeCell> cells, Vector3 origin,
        IColumnSource columns)
    {
        var vertices = new List<Vertex>();
        var indices = new List<uint>();
        foreach (var chunk in CellBatchMesher.Build(cells, columns))
        {
            // The depth-only caster quads at the end repeat what the visible ones draw
            Append(chunk.Vertices, chunk.Indices, chunk.Indices.Count - chunk.CasterIndexCount);
            Append(chunk.TranslucentVertices, chunk.TranslucentIndices, chunk.TranslucentIndices.Count);
        }
        return (vertices, indices);

        void Append(List<Vertex> added, List<uint> addedIndices, int count)
        {
            var first = (uint)vertices.Count;
            foreach (var vertex in added) vertices.Add(vertex with { Position = vertex.Position - origin });
            for (var i = 0; i < count; i++) indices.Add(addedIndices[i] + first);
        }
    }
}
