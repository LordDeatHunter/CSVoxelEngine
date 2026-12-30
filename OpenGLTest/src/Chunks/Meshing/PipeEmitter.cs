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
/// <see cref="PipeShape.Boxes"/> hands the raycast and collision. An arm reaches the cell edge; it carries an end cap
/// (<see cref="CapsArm"/>) unless it joins a pipe of its kind there, so two joined pipes meet flush with no wall between
/// them, while an arm into a container smaller than its cell (a quern, a chest, a barrel) or a see-through fluid is closed
/// instead of showing the hollow inside. Faces are lit like the other emitters'
/// (<see cref="ChunkLighting.EmitterFaceLight"/>), shaded flat, with UVs cropped from the block's tile so the casing
/// continues from core to arm.
/// </summary>
internal static class PipeEmitter
{
    internal static void EmitPipe(List<Vertex> vertices, List<uint> indices, ref uint indexOffset,
        ushort[] padded, byte[] paddedState, int pIdx, byte[] sunLight, byte[] blockLight,
        int x, int y, int z, BlockType type, Vector3 basePos)
    {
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

        // Each arm's four walls, never the root (it meets the core) and the end only where it caps
        var kind = PipeShape.KindOf(padded[pIdx]);
        for (var dir = 0; dir < PipeShape.Directions; dir++)
        {
            if ((mask & 1 << dir) == 0) continue;
            PipeShape.ArmBox(dir, out var min, out var max);
            for (var face = 0; face < PipeShape.Directions; face++)
                if (face >> 1 != dir >> 1 || face == dir && CapsArm(kind, ids[dir]))
                    Face(vertices, indices, ref indexOffset, basePos, min, max, face, type, lights);
        }
    }

    /// <summary>Whether an arm of a <paramref name="kind"/> pipe into a cell holding <paramref name="neighbor"/> carries an
    /// end cap: not where it joins a pipe of its kind (an arm toward one always joins it), nor against a block that hides
    /// the end anyway (a full opaque cube); everywhere else, a container or a fluid, it does.</summary>
    internal static bool CapsArm(PipeKind kind, ushort neighbor) =>
        PipeShape.KindOf(neighbor) != kind && !BlockType.OccludesById[neighbor];

    private static void Face(List<Vertex> vertices, List<uint> indices, ref uint indexOffset,
        Vector3 basePos, Vector3 min, Vector3 max, int face, BlockType type, ReadOnlySpan<FaceLight> lights) =>
        ChunkMesher.EmitBoxFace(vertices, indices, ref indexOffset, basePos, min, max, face,
            face == 4 ? type.Top : face == 5 ? type.Bottom : type.Side, ShadeLut[(face << 2) | 3], lights[face]);
}
