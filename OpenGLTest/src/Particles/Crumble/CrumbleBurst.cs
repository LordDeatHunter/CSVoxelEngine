using System.Collections.Generic;
using VoxelEngine.Data;

namespace VoxelEngine.Particles.Crumble;

/// <summary>The pieces of one break (or one blast) still alive and the geometry they all draw from, which never changes:
/// the renderer uploads it once (<c>CrumblePasses</c>). A piece's vertices are relative to its center.</summary>
internal sealed class CrumbleBurst(Vertex[] vertices, uint[] indices, List<CrumblePiece> pieces)
{
    internal Vertex[] Vertices { get; } = vertices;
    internal uint[] Indices { get; } = indices;
    internal List<CrumblePiece> Pieces { get; } = pieces;
}
