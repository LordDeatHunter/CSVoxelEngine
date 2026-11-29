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
/// Emits a <see cref="BlockRenderer.Pipe"/> cell from the padded snapshot (plans/TODO.md P-20): the core, less each face an
/// arm leaves it from, plus an arm toward every side <see cref="PipeShape.ConnectsTo"/> joins, exactly the boxes
/// <see cref="PipeShape.Boxes"/> hands the raycast and collision. An arm reaches the cell edge and carries no end cap, so
/// two joined pipes meet flush and an arm into a chest stops against it. Faces are lit like the other emitters'
/// (<see cref="ChunkLighting.EmitterFaceLight"/>), shaded flat, with UVs cropped from the block's tile so the casing
/// continues from core to arm.
/// </summary>
internal static class PipeEmitter
{
    // Core faces plus four walls on each of six arms
    private const int MaxQuads = PipeShape.Directions + 4 * PipeShape.Directions;

    internal static void EmitPipe(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        ushort[] padded, byte[] paddedState, int pIdx, byte[] sunLight, byte[] blockLight,
        int x, int y, int z, BlockType type, Vector3 basePos)
    {
        // Meshes are indexed with ushort: stop emitting into a full list instead of wrapping
        if (vertices.Count > ushort.MaxValue - 4 * MaxQuads) return;

        Span<ushort> ids = stackalloc ushort[PipeShape.Directions];
        Span<byte> states = stackalloc byte[PipeShape.Directions];
        for (var dir = 0; dir < PipeShape.Directions; dir++)
        {
            ids[dir] = padded[pIdx + FaceNeighborDelta[dir]];
            states[dir] = paddedState[pIdx + FaceNeighborDelta[dir]];
        }
        var mask = PipeShape.ConnectionMask(padded[pIdx], paddedState[pIdx], ids, states);

        Span<FaceLight> lights = stackalloc FaceLight[6];
        var lightBase = LightIdx(x, y, z);
        for (var i = 0; i < 6; i++)
            lights[i] = EmitterFaceLight(i, padded, pIdx, sunLight, blockLight, lightBase, lightBase);

        PipeShape.CoreBox(out var coreMin, out var coreMax);
        for (var face = 0; face < PipeShape.Directions; face++)
            if ((mask & 1 << face) == 0)
                Face(vertices, indices, ref indexOffset, basePos, coreMin, coreMax, face, type, lights);

        // Each arm's four walls: every face but the two along its own axis (the end meets its neighbor, the root the core)
        for (var dir = 0; dir < PipeShape.Directions; dir++)
        {
            if ((mask & 1 << dir) == 0) continue;
            PipeShape.ArmBox(dir, out var min, out var max);
            for (var face = 0; face < PipeShape.Directions; face++)
                if (face >> 1 != dir >> 1)
                    Face(vertices, indices, ref indexOffset, basePos, min, max, face, type, lights);
        }
    }

    private static void Face(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        Vector3 basePos, Vector3 min, Vector3 max, int face, BlockType type, ReadOnlySpan<FaceLight> lights) =>
        ChunkMesher.EmitBoxFace(vertices, indices, ref indexOffset, basePos, min, max, face,
            face == 4 ? type.Top : face == 5 ? type.Bottom : type.Side, ShadeLut[(face << 2) | 3], lights[face]);
}
