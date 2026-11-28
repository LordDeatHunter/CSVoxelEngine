using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using static VoxelEngine.Chunks.Meshing.ChunkLighting;
using static VoxelEngine.Chunks.Meshing.ChunkFaceTables;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Emits a <see cref="BlockRenderer.Beam"/> cell from the padded snapshot: the beam's body along its axis plus a
/// stub toward every neighbor beam <see cref="BeamShape.ConnectsTo"/> reaches, exactly the boxes
/// <see cref="BeamShape.Boxes"/> hands the raycast and collision. A stub carries no end face (it meets the neighbor's
/// end), and the body's end faces are left out where the cell beyond is a beam or an occluder, so a joint shows no
/// buried face. The end tile is the one on the block model's north face, the bark the one on its up face (the model's
/// boxes are partial, so <see cref="BlockType.FaceTiles"/> has no per-face tile to read). Faces are lit like the
/// other emitters', shaded flat.
/// </summary>
internal static class BeamEmitter
{
    internal static void EmitBeam(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        ushort[] padded, byte[] paddedState, int pIdx, byte[] sunLight, byte[] blockLight,
        int x, int y, int z, BlockType type, Vector3 basePos)
    {
        // Meshes are indexed with ushort: stop emitting into a full list instead of wrapping
        if (vertices.Count > ushort.MaxValue - 4 * 6 * (1 + BeamShape.Directions)) return;

        Span<ushort> ids = stackalloc ushort[BeamShape.Directions];
        Span<byte> states = stackalloc byte[BeamShape.Directions];
        for (var dir = 0; dir < BeamShape.Directions; dir++)
        {
            ids[dir] = padded[pIdx + FaceNeighborDelta[dir]];
            states[dir] = paddedState[pIdx + FaceNeighborDelta[dir]];
        }

        var axis = BeamShape.AxisOf(paddedState[pIdx]);
        var mask = BeamShape.ConnectionMask(paddedState[pIdx], ids, states);

        Span<FaceLight> lights = stackalloc FaceLight[6];
        var lightBase = LightIdx(x, y, z);
        for (var i = 0; i < 6; i++)
            lights[i] = EmitterFaceLight(i, padded, pIdx, sunLight, blockLight, lightBase, lightBase);

        var (endTile, barkTile) = Tiles(type);

        BeamShape.BodyBox(axis, out var min, out var max);
        for (var face = 0; face < BeamShape.Directions; face++)
        {
            var along = BeamShape.AxisOfDirection(face) == axis;
            if (along && (BlockType.Occludes(ids[face]) || BlockType.ById[ids[face]] is { Renderer: BlockRenderer.Beam }))
                continue;
            Face(vertices, indices, ref indexOffset, basePos, min, max, face, along ? endTile : barkTile, lights);
        }

        for (var dir = 0; dir < BeamShape.Directions; dir++)
        {
            if ((mask & 1 << dir) == 0) continue;
            BeamShape.StubBox(dir, out min, out max);
            for (var face = 0; face < BeamShape.Directions; face++)
            {
                // Neither the end toward the neighbor nor the end buried in the body
                if (BeamShape.AxisOfDirection(face) == BeamShape.AxisOfDirection(dir)) continue;
                Face(vertices, indices, ref indexOffset, basePos, min, max, face, barkTile, lights);
            }
        }
    }

    // The end tile (the baked model's north face) and the bark tile (its up face), from the quads themselves
    private static (ushort End, ushort Bark) Tiles(BlockType type)
    {
        ushort end = 0, bark = 0;
        foreach (var quad in type.BakedModel!.Quads)
        {
            if (quad.Face == 0) end = quad.Tile;
            else if (quad.Face == 4) bark = quad.Tile;
        }
        return (end, bark);
    }

    private static void Face(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        Vector3 basePos, Vector3 min, Vector3 max, int face, ushort tile, ReadOnlySpan<FaceLight> lights) =>
        ChunkMesher.EmitBoxFace(vertices, indices, ref indexOffset, basePos, min, max, face, tile,
            ShadeLut[(face << 2) | 3], lights[face]);
}
