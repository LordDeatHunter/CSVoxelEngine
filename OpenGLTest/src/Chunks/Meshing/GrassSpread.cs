using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Lighting;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Turf spreading onto the blocks beside it (<see cref="BlockType.SpreadsTurf"/>): on the top of a plain opaque cube, a
/// strip of the turf's side overlay along every edge it shares with turf, roots at the edge and blades pointing away, and
/// a corner tile (<see cref="BlockType.SpreadCornerTile"/>) where it only touches turf diagonally. The receiving block
/// emits it, lit with its own top's corner values and colored by the turf's palette. Such a top is cut into quarters, and
/// what lies on a quarter has the quarter's very corners, so at identical depth it wins under Lequal like a grass side's
/// overlay. A strip ends halfway across, where its tile is empty: drawn over the whole block it would end where the tile
/// repeats, and filtering would bleed the roots in along the far edge. <see cref="ShadowCasterMesh"/> lays the
/// overlays out as the camera range's tail, which chunks past <see cref="SurfaceShadingConfig.GrassSpreadReachBlocks"/>
/// leave off; the quarters below them stay. Both mesh paths call <see cref="EmitTop"/> in place of the plain top.
/// </summary>
internal static class GrassSpread
{
    // The up face in CubeFaces order
    private const int Up = 4;

    /// <summary>Whether turf lies on face <paramref name="f"/> of the <paramref name="type"/> at padded index
    /// <paramref name="pIdx"/>: the dry, open top of a plain opaque cube that is no turf itself but touches some. The fast
    /// leaf style (<see cref="LeafStyle.Fast"/>) spreads none at all.</summary>
    internal static bool Takes(BlockType type, int f, ushort[] padded, int pIdx)
    {
        if (f != Up || (type.SolidCasterFaces >> Up & 1) == 0 || type.BiomeTint != null || !LeafStyle.GrowsFringe
            || BlockType.HoldsFluid(padded[pIdx + Padded])) return false;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            if (TurfAt(padded, pIdx, dx, dz) != null) return true;
        return false;
    }

    /// <summary>Whether a quad with this vertex is one of the overlays: a spread tile lying flat, where the turf's own
    /// sides wear the same one upright.</summary>
    internal static bool IsOverlay(in Vertex vertex) => (vertex.Normal & 7) == Up && BlockType.IsSpreadLayer(vertex.Layer);

    /// <summary>
    /// Emits the top of the <paramref name="type"/> at padded index <paramref name="pIdx"/>, chunk-local
    /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>), as quarters with what spreads onto each, lit
    /// with the top's corner values (<see cref="CubeFaces"/> order).
    /// </summary>
    internal static void EmitTop(List<Vertex> vertices, List<uint> indices, ref uint indexOffset, BlockType type,
        ushort[] padded, int pIdx, int x, int y, int z, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
        ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, in BiomeTintFields fields)
    {
        var cell = new Vector3(x, y, z);
        // The quarter's own corner values, which everything on it shares
        Span<byte> qShade = stackalloc byte[4];
        Span<float> qSun = stackalloc float[4];
        Span<float> qBlock = stackalloc float[4];
        Span<ushort> qTint = stackalloc ushort[4];
        Span<Vertex> quad = stackalloc Vertex[4];
        for (var dx = -1; dx <= 1; dx += 2)
        for (var dz = -1; dz <= 1; dz += 2)
        {
            for (var j = 0; j < 4; j++)
            {
                var local = QuarterCorner(dx, dz, j);
                qShade[j] = (byte)MathF.Round(Lerp(shade[0], shade[1], shade[2], shade[3], local));
                qSun[j] = Lerp(sun[0], sun[1], sun[2], sun[3], local);
                qBlock[j] = Lerp(block[0], block[1], block[2], block[3], local);
                qTint[j] = TintAt(lightTint, block, local);
                quad[j] = new Vertex(cell + local, qShade[j], qShade[j], qShade[j], 255, ChunkFaceTables.CropUv(Up, local),
                    type.FaceTiles[Up], qSun[j], qBlock[j], CubeFaces[Up].normal, tint: qTint[j]);
            }
            AddQuad(vertices, indices, ref indexOffset, quad);

            var besideX = TurfAt(padded, pIdx, dx, 0);
            var besideZ = TurfAt(padded, pIdx, 0, dz);
            // A strip along either edge covers the corner already
            var diagonal = besideX == null && besideZ == null ? TurfAt(padded, pIdx, dx, dz) : null;
            for (var side = 0; side < 3; side++)
            {
                if ((side == 0 ? besideX : side == 1 ? besideZ : diagonal) is not { } turf) continue;
                var field = fields.Field(turf.BiomeTint!.Palette);
                for (var j = 0; j < 4; j++)
                {
                    var local = QuarterCorner(dx, dz, j);
                    // How far from the turf along each axis
                    var fromX = dx > 0 ? 1f - local.X : local.X;
                    var fromZ = dz > 0 ? 1f - local.Z : local.Z;
                    // A strip's tile has its roots along the top edge, the corner's grows out of its bottom right corner
                    var uv = side == 0 ? new Vector2(local.Z, fromX)
                        : side == 1 ? new Vector2(local.X, fromZ) : new Vector2(1f - fromX, 1f - fromZ);
                    BiomeTint.Shade(qShade[j], field.Sample(x + local.X, z + local.Z), out var r, out var g, out var b);
                    quad[j] = new Vertex(cell + local, r, g, b, 255, uv, side == 2 ? turf.SpreadCornerTile : turf.BiomeTint.Tinted[0],
                        qSun[j], qBlock[j], CubeFaces[Up].normal, tint: qTint[j], biomeTint: true);
                }
                AddQuad(vertices, indices, ref indexOffset, quad);
            }
        }
    }

    // Corner j (CubeFaces order) of the top's quarter toward (dx, dz), in the cell
    private static Vector3 QuarterCorner(int dx, int dz, int j)
    {
        var corner = CubeFaces[Up].face[j];
        return new Vector3((corner.X + (dx > 0 ? 1f : 0f)) * 0.5f, 1f, (corner.Z + (dz > 0 ? 1f : 0f)) * 0.5f);
    }

    private static void AddQuad(List<Vertex> vertices, List<uint> indices, ref uint indexOffset, ReadOnlySpan<Vertex> quad)
    {
        foreach (var vertex in quad) vertices.Add(vertex);
        indices.Add(indexOffset + 0);
        indices.Add(indexOffset + 1);
        indices.Add(indexOffset + 2);
        indices.Add(indexOffset + 0);
        indices.Add(indexOffset + 2);
        indices.Add(indexOffset + 3);
        indexOffset += 4;
    }

    // The turf at that offset whose top is open, or null
    private static BlockType? TurfAt(ushort[] padded, int pIdx, int dx, int dz)
    {
        var at = pIdx + dx * PaddedSq + dz;
        return BlockType.ById[padded[at]] is { SpreadsTurf: true } turf && !BlockType.Occludes(padded[at + Padded]) ? turf : null;
    }

    // Between the up face's corners, which lie at (0,0), (0,1), (1,1), (1,0) in x and z
    private static float Lerp(float c0, float c1, float c2, float c3, Vector3 local) =>
        (c0 + (c1 - c0) * local.Z) * (1f - local.X) + (c3 + (c2 - c3) * local.Z) * local.X;

    // The lamp color code there: the corners' own at a corner, their mix by lamp light between them
    private static ushort TintAt(ReadOnlySpan<ushort> tint, ReadOnlySpan<float> block, Vector3 local)
    {
        if (tint[0] == tint[1] && tint[1] == tint[2] && tint[2] == tint[3]) return tint[0];
        Span<float> weights = stackalloc float[BlockLightPalette.MaxSlots];
        weights.Clear();
        for (var j = 0; j < 4; j++)
        {
            var corner = CubeFaces[Up].face[j];
            if (corner == local) return tint[j];
            var share = block[j] * (1f - MathF.Abs(corner.X - local.X)) * (1f - MathF.Abs(corner.Z - local.Z));
            var second = (tint[j] >> 6) / (float)LightTint.WeightDivisor;
            weights[tint[j] & 7] += share * (1f - second);
            weights[tint[j] >> 3 & 7] += share * second;
        }
        return (ushort)LightTint.FromWeights(weights);
    }
}
