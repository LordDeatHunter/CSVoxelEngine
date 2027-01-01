using System.Runtime.CompilerServices;
using VoxelEngine.Data;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>The four vertices of one quad, by value.</summary>
[InlineArray(QuadIndices.VerticesPerQuad)]
internal struct VertexQuad
{
    private Vertex _corner;
}
