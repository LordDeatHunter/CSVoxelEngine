using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using static VoxelEngine.Chunks.Chunk;
using static VoxelEngine.Chunks.Meshing.ChunkLighting;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// One cell's geometry exactly as the chunk mesh draws it: the same neighborhood resolve and padded snapshot as a
/// chunk build (<see cref="ChunkMeshBuilder"/>), then <see cref="VoxelEmitter"/> over that one cell, so its neighbors
/// cull, connect and shade it as in the world (a beam's stubs, a pane's arms, a trunk's taper, a chopped face).
/// Opaque and blended quads come back in one list, in cell-local space (the cell spans 0..1). The light volume stays
/// dark: a standalone copy is lit per draw (<c>uEntitySun</c>) and never reads vertex light, so no light flood runs,
/// and the vertex light is the only thing that differs from the chunk mesh. Reuses its buffers, so a
/// cell meshed every frame allocates nothing; one instance per thread, since it shares the thread's
/// <see cref="MeshScratch"/>.
/// </summary>
internal sealed class CellMesher
{
    private readonly ushort[] _padded = new ushort[PaddedCount];
    private readonly byte[] _paddedState = new byte[PaddedCount];
    private readonly byte[] _sunLight = new byte[LightCount];
    private readonly byte[] _blockLight = new byte[LightCount];
    private readonly List<Vertex> _blended = [];
    private readonly List<uint> _blendedIndices = [];

    /// <summary>
    /// Replaces <paramref name="vertices"/> and <paramref name="indices"/> with world cell (x, y, z)'s geometry.
    /// False, with both lists empty, when the cell cannot be meshed the way its chunk would be: its chunk, a face
    /// neighbor chunk or a terrain column has not arrived. A cell the chunk mesh leaves empty (air, a chest, an ingot
    /// pile, a multiblock part) meshes to empty lists and returns true.
    /// </summary>
    internal bool TryMesh(ChunkManager chunks, int x, int y, int z, List<Vertex> vertices, List<uint> indices)
    {
        vertices.Clear();
        indices.Clear();
        int cx = x >> SizeShift, cy = y >> SizeShift, cz = z >> SizeShift;
        if (!chunks.Chunks.TryGetValue(cx, cy, cz, out var chunk) || !chunk.IsBlockDataReady) return false;

        var scratch = MeshScratch.Current;
        try
        {
            if (!ChunkMeshBuilder.TryResolveNeighbors(chunk, chunks, scratch.Neighbors, scratch.NeighborBlocks, scratch.NeighborStates)
                || !FillColumns(chunks.ColumnSource, cx, cz, scratch.Columns))
                return false;
            ChunkMeshBuilder.FillPaddedSnapshot(_padded, _paddedState, scratch.NeighborBlocks, scratch.NeighborStates);
            scratch.FillSecondBelow(scratch.NeighborBlocks[10]);
            ChunkMeshBuilder.SeeThroughFlooded(_padded, _paddedState, scratch.WheelHubs);
            scratch.WheelHubs.Clear();

            _blended.Clear();
            _blendedIndices.Clear();
            var emitter = new VoxelEmitter(_padded, _paddedState, _sunLight, _blockLight, scratch.Columns,
                cx * Size, cy * Size, cz * Size, chunks.MeshBuffers, chunks.ChopDamage, chunks.SwingingCells,
                vertices, indices)
            {
                // Given, so the emitter never rents the pooled blended buffers
                TVertices = _blended, TIndices = _blendedIndices,
            };
            int lx = x & SizeMask, ly = y & SizeMask, lz = z & SizeMask;
            emitter.Emit(lx, ly, lz);

            var blendedBase = (uint)vertices.Count;
            vertices.AddRange(_blended);
            foreach (var index in _blendedIndices)
                indices.Add((index + blendedBase));

            var origin = new Vector3(lx, ly, lz);
            for (var i = 0; i < vertices.Count; i++)
            {
                var vertex = vertices[i];
                vertex.Position -= origin;
                vertices[i] = vertex;
            }
            return true;
        }
        finally
        {
            scratch.ClearNeighbors();
            scratch.ClearColumns();
        }
    }
}
