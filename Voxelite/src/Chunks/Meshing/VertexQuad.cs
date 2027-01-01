using System.Runtime.CompilerServices;
using Voxelite.Data;
using Voxelite.Rendering.Geometry;

namespace Voxelite.Chunks.Meshing;

/// <summary>The four vertices of one quad, by value.</summary>
[InlineArray(QuadIndices.VerticesPerQuad)]
internal struct VertexQuad
{
    private Vertex _corner;
}
