using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The bushy canopy outline: a leaf block with a fringe tile (<see cref="BlockType.HasFringe"/>)
/// grows an X of two crossed fins out of every face that looks out of the canopy, like a cross
/// plant's planes: each fin stands perpendicular to the face along one of its diagonals (turned a
/// hashed few degrees off it), roots <see cref="SurfaceShadingConfig.LeafFringeInset"/> behind the
/// face, sticks a hashed height out of it and runs past the face's corners, wearing a sparse tile of
/// loose leaf clumps. The tufts spill over the canopy's edges and corners, so the cube outline breaks
/// up. Each fin is drawn from both sides (the chunk pass culls back faces). Both mesh paths call
/// <see cref="Emit"/> with the face's own corner values, so their output stays identical.
/// </summary>
internal static class LeafFringe
{
    /// <summary>A bound on how far past its cell a fringe vertex can stand: the tallest fin plus its
    /// half span (which bounds its reach past the cell along the face). Must stay within
    /// <c>ReflectionCull.MeshOverhangBlocks</c>, the reach every chunk cull already allows a vertex
    /// past the chunk's box.</summary>
    internal const float ReachBlocks = SurfaceShadingConfig.LeafFringeHeightMax + SurfaceShadingConfig.LeafFringeHalfSpan;

    /// <summary>Whether the face of fringe block <paramref name="type"/> toward
    /// <paramref name="neighbor"/> looks out of the canopy: a face against another fringe block is
    /// inside the crown and grows none. The fast leaf style (<see cref="LeafStyle.Fast"/>) grows none at all.</summary>
    internal static bool Grows(BlockType type, ushort neighbor) =>
        type.HasFringe && LeafStyle.Current != LeafStyle.Fast && BlockType.ById[neighbor] is not { HasFringe: true };

    /// <summary>
    /// Emits the fringe fins of face <paramref name="f"/> of the cell at chunk-local
    /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), lit with the face's own
    /// corner values (<see cref="CubeFaces"/> order): each fin end takes the corner its diagonal
    /// points at. A biome-tinted block tints its fringe from the same palette, sampled at the face's
    /// corners so the fringe matches the leaves behind it.
    /// </summary>
    internal static void Emit(List<Vertex> vertices, List<uint> indices, ref uint indexOffset,
        BlockType type, int f, int x, int y, int z, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
        ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, in BiomeTintFields fields)
    {
        var hash = Hash(x, y, z, f);
        var height = SurfaceShadingConfig.LeafFringeHeightMin
                     + (SurfaceShadingConfig.LeafFringeHeightMax - SurfaceShadingConfig.LeafFringeHeightMin)
                     * ((hash & 0xFF) / 255f);
        // Shift the clumps by whole texels so neighboring fins do not repeat one pattern
        var uvShift = new Vector2(((hash >> 8) & 31) / 32f, ((hash >> 13) & 31) / 32f);

        var (normal, corners) = CubeFaces[f];
        var cell = new Vector3(x, y, z);
        // The face's in-plane axes from corner 0: its diagonals run toward corners 2 and 3
        var e1 = corners[1] - corners[0];
        var e2 = corners[3] - corners[0];
        var center = cell + (corners[0] + corners[2]) * 0.5f;
        var jitter = SurfaceShadingConfig.LeafFringeJitterDegrees * MathF.PI / 180f;
        // Fin 0 runs corner 0 -> 2, fin 1 corner 1 -> 3; each turns by its own hashed angle
        // (never exactly zero), so no two fins along one diagonal line share a plane
        var angle0 = MathF.PI / 4f + jitter * (((hash >> 18) & 63) / 63f * 2f - 1f);
        var angle1 = 3f * MathF.PI / 4f + jitter * (((hash >> 24) & 0xFF) / 255f * 2f - 1f);
        EmitFin(vertices, indices, ref indexOffset, type, f, cell, center, normal, e1, e2, angle0, 0, 2,
            height, uvShift, shade, sun, block, lightTint, in fields);
        EmitFin(vertices, indices, ref indexOffset, type, f, cell, center, normal, e1, e2, angle1, 1, 3,
            height, uvShift + new Vector2(0.5f, 0f), shade, sun, block, lightTint, in fields);
    }

    /// <summary>One fin through the face center along <c>cos(angle) e1 + sin(angle) e2</c>, its
    /// near end lit as corner <paramref name="from"/> and its far end as <paramref name="to"/>,
    /// emitted twice with opposite windings.</summary>
    private static void EmitFin(List<Vertex> vertices, List<uint> indices, ref uint indexOffset,
        BlockType type, int f, Vector3 cell, Vector3 center, Vector3 normal, Vector3 e1, Vector3 e2,
        float angle, int from, int to, float height, Vector2 uvShift, ReadOnlySpan<byte> shade,
        ReadOnlySpan<float> sun, ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, in BiomeTintFields fields)
    {
        var halfSpan = SurfaceShadingConfig.LeafFringeHalfSpan;
        var inset = SurfaceShadingConfig.LeafFringeInset;
        var along = (MathF.Cos(angle) * e1 + MathF.Sin(angle) * e2) * halfSpan;
        var root = -normal * inset;
        var tip = normal * height;
        // Near root, near tip, far tip, far root: the tile runs along the fin and up out of the face,
        // one tile per block either way
        Span<Vector3> positions = [center - along + root, center - along + tip, center + along + tip, center + along + root];
        var tall = inset + height;
        Span<Vector2> uvs = [new(0f, tall), new(0f, 0f), new(2f * halfSpan, 0f), new(2f * halfSpan, tall)];
        Span<int> cornerOf = [from, from, to, to];

        var tint = type.BiomeTint;
        Span<Vertex> fin = stackalloc Vertex[4];
        for (var j = 0; j < 4; j++)
        {
            var c = cornerOf[j];
            byte r = shade[c], g = shade[c], b = shade[c];
            if (tint != null)
            {
                var facePoint = cell + CubeFaces[f].face[c];
                BiomeTint.Shade(shade[c], fields.Field(tint.Palette).Sample(facePoint.X, facePoint.Z), out r, out g, out b);
            }

            fin[j] = new Vertex(positions[j], r, g, b, 255, uvs[j] + uvShift, type.FringeTile, sun[c], block[c], normal,
                type.Sway ? 1f : 0f, tint: lightTint[c], biomeTint: tint != null);
        }

        EmitBothSides(vertices, indices, ref indexOffset, fin);
    }

    /// <summary>Emits a quad to be seen from both sides (the chunk pass culls back faces): the front side 0-1-2-3, then
    /// the back side, the same corners wound 0-3-2-1, each its own four vertices so every quad stays four consecutive
    /// vertices. The pair is the twin <see cref="ShadowCasterMesh.Compose"/> looks for.</summary>
    internal static void EmitBothSides(List<Vertex> vertices, List<uint> indices, ref uint indexOffset,
        ReadOnlySpan<Vertex> quad)
    {
        for (var side = 0; side < 2; side++)
        {
            for (var j = 0; j < 4; j++)
                vertices.Add(quad[side == 0 ? j : (4 - j) & 3]);
            indices.Add(indexOffset + 0);
            indices.Add(indexOffset + 1);
            indices.Add(indexOffset + 2);
            indices.Add(indexOffset + 0);
            indices.Add(indexOffset + 2);
            indices.Add(indexOffset + 3);
            indexOffset += 4;
        }
    }

    private static uint Hash(int x, int y, int z, int f)
    {
        var h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(f * 2654435761u);
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        return h ^ (h >> 16);
    }
}
