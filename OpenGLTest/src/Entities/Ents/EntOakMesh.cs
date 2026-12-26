using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.Entities.Ents;

/// <summary>
/// The mesh of an <see cref="EntOak"/>, made by the chunk mesher itself (<see cref="CellBatchMesher"/>), so its bark and its
/// leaves are those of the blocks beside it, at the leaf style in force and in the foliage tint of its own columns. In three
/// parts, which are not always drawn together: the wood, which gives way to the ent's own trunk once it wakes, the leaves,
/// and the fins of their fringe, which a distant crown goes without (<see cref="FringeDistance"/>). GL-free, built on a
/// worker.
/// </summary>
public sealed class EntOakMesh
{
    private EntOakMesh()
    {
    }

    /// <summary>One part's quads, about the oak's origin.</summary>
    public sealed class Part
    {
        /// <summary>Its vertices.</summary>
        public List<Vertex> Vertices { get; } = [];

        /// <summary>Its triangles, three indices into <see cref="Vertices"/> each.</summary>
        public List<uint> Indices { get; } = [];
    }

    /// <summary>The trunk and the branches.</summary>
    public Part Wood { get; } = new();

    /// <summary>The leaf cubes.</summary>
    public Part Leaves { get; } = new();

    /// <summary>The fins that make the crown's outline bushy.</summary>
    public Part Fins { get; } = new();

    /// <summary>Meshes <paramref name="cells"/> about <paramref name="origin"/>, tinted by
    /// <paramref name="columns"/>, which must have their columns (<see cref="EntOak.HasColumns"/>).</summary>
    public static EntOakMesh Build(IReadOnlyList<TreeCell> cells, Vector3 origin, IColumnSource columns)
    {
        var mesh = new EntOakMesh();
        foreach (var chunk in CellBatchMesher.Build(cells, columns))
            mesh.Take(chunk, origin);
        return mesh;
    }

    // Sorts one chunk's quads into the parts. The depth-only caster quads repeat what the visible ones draw
    private void Take(ChunkMeshData chunk, Vector3 origin)
    {
        // A vertex belongs to one quad, and so to one part: where it went, or -1
        var moved = new int[chunk.Vertices.Count];
        Array.Fill(moved, -1);
        var visible = chunk.Indices.Count - chunk.CasterIndexCount;
        for (var i = 0; i < visible; i++)
        {
            var index = (int)chunk.Indices[i];
            var vertex = chunk.Vertices[index];
            var part = BlockType.IsFringeLayer(vertex.Layer) ? Fins : vertex.IsSwaying ? Leaves : Wood;
            if (moved[index] < 0)
            {
                moved[index] = part.Vertices.Count;
                vertex.Position -= origin;
                part.Vertices.Add(vertex);
            }
            part.Indices.Add((uint)moved[index]);
        }
    }
}
