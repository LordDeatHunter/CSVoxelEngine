using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The bushy canopy outline: a leaf block with a fringe tile (<see cref="BlockType.HasFringe"/>)
/// draws one extra quad in front of every face that looks out of the canopy, standing a hashed
/// distance off the face and reaching <see cref="SurfaceShadingConfig.LeafFringeOverhang"/> past
/// each of its edges, wearing a sparse tile of loose leaf clumps. Neighboring fringes overlap at
/// different depths, so the clumps spill over the canopy's edges and corners and the cube outline
/// breaks up. Both mesh paths call <see cref="Emit"/> with the face's own corner values, so their
/// output stays identical.
/// </summary>
internal static class LeafFringe
{
    /// <summary>How far past its cell a fringe vertex can stand: the deepest offset plus the
    /// overhang. Must stay within <c>ReflectionCull.MeshOverhangBlocks</c>, the reach every chunk
    /// cull already allows a vertex past the chunk's box.</summary>
    internal const float ReachBlocks = SurfaceShadingConfig.LeafFringeOffsetMax + SurfaceShadingConfig.LeafFringeOverhang;

    /// <summary>Whether the face of fringe block <paramref name="type"/> toward
    /// <paramref name="neighbor"/> looks out of the canopy: a face against another fringe block is
    /// inside the crown and grows none.</summary>
    internal static bool Grows(BlockType type, ushort neighbor) =>
        type.HasFringe && BlockType.ById[neighbor] is not { HasFringe: true };

    /// <summary>
    /// Emits the fringe quad of face <paramref name="f"/> of the cell at chunk-local
    /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), lit with the face's own
    /// corner values (<see cref="CubeFaces"/> order). A biome-tinted block tints its fringe from
    /// the same palette, sampled at the face's corners so the fringe matches the leaves behind it.
    /// </summary>
    internal static void Emit(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset,
        BlockType type, int f, int x, int y, int z, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
        ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, in BiomeTintFields fields)
    {
        if (vertices.Count > ushort.MaxValue - 3) return;

        var hash = Hash(x, y, z, f);
        var offset = SurfaceShadingConfig.LeafFringeOffsetMin
                     + (SurfaceShadingConfig.LeafFringeOffsetMax - SurfaceShadingConfig.LeafFringeOffsetMin)
                     * ((hash & 0xFF) / 255f);
        // Shift the clumps by whole texels so neighboring fringes do not repeat one pattern
        var uvShift = new Vector2(((hash >> 8) & 31) / 32f, ((hash >> 13) & 31) / 32f);
        var overhang = SurfaceShadingConfig.LeafFringeOverhang;
        var span = 1f + 2f * overhang;

        var (normal, corners) = CubeFaces[f];
        var inPlane = Vector3.One - Vector3.Abs(normal);
        var cell = new Vector3(x, y, z);
        var tint = type.BiomeTint;
        for (var j = 0; j < 4; j++)
        {
            var corner = corners[j];
            var position = cell + corner + (corner - new Vector3(0.5f)) * inPlane * (2f * overhang) + normal * offset;
            var uv = ChunkFaceTables.TiledUv(f, corner, Vector3.One) * span - new Vector2(overhang) + uvShift;
            byte r = shade[j], g = shade[j], b = shade[j];
            if (tint != null)
            {
                var facePoint = cell + corner;
                BiomeTint.Shade(shade[j], fields.Field(tint.Palette).Sample(facePoint.X, facePoint.Z), out r, out g, out b);
            }

            vertices.Add(new Vertex(position, r, g, b, 255, uv, type.FringeTile, sun[j], block[j], normal,
                type.Sway ? 1f : 0f, tint: lightTint[j], biomeTint: tint != null));
        }

        indices.Add((ushort)(indexOffset + 0));
        indices.Add((ushort)(indexOffset + 1));
        indices.Add((ushort)(indexOffset + 2));
        indices.Add((ushort)(indexOffset + 0));
        indices.Add((ushort)(indexOffset + 2));
        indices.Add((ushort)(indexOffset + 3));
        indexOffset += 4;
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
