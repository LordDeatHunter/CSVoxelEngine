using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Lighting;
using VoxelEngine.Graphics;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// Blocks spreading onto the tops of the blocks beside them (<see cref="BlockType.Spreads"/>: turf, sand, planks): the top
/// of a plain opaque cube wears the tile that lies there on the neighbor's sheet (<see cref="BlockType.SpreadTiles"/>), a
/// strip along every edge it shares with one and a corner where it only touches one diagonally, so the drawing runs on.
/// Of two such blocks the one of the higher <see cref="BlockType.SpreadRank"/> lies on the other. Between two different ones
/// of one rank their world positions decide, so a border between them weaves in and out, the same way from either side. A
/// block's white- or blacklist (<see cref="BlockType.MaySpreadOnto"/>) may keep it off, and one with a solid block on it spreads nowhere. The receiving block
/// emits it, lit with its own top's corner values. Such a top is cut into quarters, and what lies on a quarter has the
/// quarter's very corners, so at identical depth it wins under Lequal like a grass side's overlay. A tile goes only onto
/// the quarters it has texels in (<see cref="TextureAtlas.TileQuarters"/>): where it is empty it would still bleed its
/// other edge in, as the sampler repeats it. <see cref="ShadowCasterMesh"/> lays the overlays out as the camera range's
/// tail, which chunks past <see cref="SurfaceShadingConfig.TopSpreadReachBlocks"/> leave off; the quarters below them
/// stay. Both mesh paths call <see cref="EmitTop"/> in place of the plain top.
/// </summary>
internal static class TopSpread
{
    // The up face in CubeFaces order
    internal const int Up = 4;

    // The eight blocks around one, the four beside it first
    private static readonly (int X, int Z)[] Around = [(-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)];

    /// <summary>Whether something lies on face <paramref name="f"/> of the <paramref name="type"/> at padded index
    /// <paramref name="pIdx"/> and world cell <paramref name="world"/>: the dry top of a plain opaque cube with a block
    /// around it that spreads onto it. The fast leaf style (<see cref="LeafStyle.Fast"/>) spreads none at all.</summary>
    internal static bool Takes(BlockType type, int f, ushort[] padded, int pIdx, (int X, int Y, int Z) world)
    {
        if (f != Up || (type.SolidCasterFaces >> Up & 1) == 0 || !LeafStyle.GrowsFringe
            || BlockType.HoldsFluid(padded[pIdx + Padded])) return false;
        foreach (var (x, z) in Around)
            if (SpreaderAt(padded, pIdx, x, z, type, world) != null) return true;
        return false;
    }

    /// <summary>Whether a quad with this vertex is one of the overlays: a spread tile lying flat, where turf's own sides
    /// wear the same one upright.</summary>
    internal static bool IsOverlay(in Vertex vertex) => (vertex.Normal & 7) == Up && BlockType.IsSpreadLayer(vertex.Layer);

    /// <summary>
    /// Emits the top of the <paramref name="type"/> at padded index <paramref name="pIdx"/>, chunk-local
    /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) and at <paramref name="world"/> in the world, as quarters with what spreads onto each, lit
    /// with the top's corner values (<see cref="CubeFaces"/> order). The quarters go to <paramref name="topVertices"/> and
    /// <paramref name="topIndices"/>, drawn no later than what lies on them, which goes to <paramref name="vertices"/> and
    /// <paramref name="indices"/>; both may be the same lists.
    /// </summary>
    internal static void EmitTop(List<Vertex> topVertices, List<uint> topIndices, ref uint topOffset,
        List<Vertex> vertices, List<uint> indices, ref uint indexOffset, BlockType type,
        ushort[] padded, int pIdx, int x, int y, int z, (int X, int Y, int Z) world, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
        ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, in BiomeTintFields fields)
    {
        // What lies on the top by direction (Around), as block ids; air where nothing does
        Span<ushort> lying = stackalloc ushort[8];
        for (var way = 0; way < Around.Length; way++)
        {
            var (toX, toZ) = Around[way];
            lying[way] = SpreaderAt(padded, pIdx, toX, toZ, type, world)?.Id ?? BlockType.Air;
        }
        // A strip of the same block along either edge covers the corner between them already. Where the block at that edge is
        // the same one but lies under this top, of one rank with it, the corner would lie there cut off from its block
        for (var way = 4; way < Around.Length; way++)
        for (var side = 0; side < 4; side++)
        {
            if (lying[way] == BlockType.Air || (Around[side].X != Around[way].X && Around[side].Z != Around[way].Z)) continue;
            var beside = padded[pIdx + Around[side].X * PaddedSq + Around[side].Z];
            if (lying[side] == lying[way] || (beside == lying[way] && BlockType.ById[beside]!.SpreadRank == type.SpreadRank))
                lying[way] = BlockType.Air;
        }
        Span<int> order = stackalloc int[8];
        order = order[..DrawOrder(lying, world, order)];

        var cell = new Vector3(x, y, z);
        // The quarter's own corner values, which everything on it shares
        Span<byte> qShade = stackalloc byte[4];
        Span<float> qSun = stackalloc float[4];
        Span<float> qBlock = stackalloc float[4];
        Span<ushort> qTint = stackalloc ushort[4];
        Span<Vertex> quad = stackalloc Vertex[4];
        for (var dx = 0; dx <= 1; dx++)
        for (var dz = 0; dz <= 1; dz++)
        {
            for (var j = 0; j < 4; j++)
            {
                var local = QuarterCorner(dx, dz, j);
                qShade[j] = (byte)MathF.Round(Lerp(shade[0], shade[1], shade[2], shade[3], local));
                qSun[j] = Lerp(sun[0], sun[1], sun[2], sun[3], local);
                qBlock[j] = Lerp(block[0], block[1], block[2], block[3], local);
                qTint[j] = TintAt(lightTint, block, local);
            }
            // The top itself, then what lies on it, lowest rank first
            Fill(quad, type, type.BiomeTint?.Tinted[Up] ?? type.FaceTiles[Up], qShade, qSun, qBlock, qTint, in fields);
            AddQuad(topVertices, topIndices, ref topOffset, quad);
            foreach (var way in order)
            {
                var other = BlockType.ById[lying[way]]!;
                var tile = other.SpreadTiles[BlockType.SpreadIndex(Around[way].X, Around[way].Z)];
                if (!TextureAtlas.HasTexels(tile, dx, 1 - dz)) continue;
                Fill(quad, other, tile, qShade, qSun, qBlock, qTint, in fields);
                AddQuad(vertices, indices, ref indexOffset, quad);
            }

            void Fill(Span<Vertex> quad, BlockType wears, ushort tile, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
                ReadOnlySpan<float> block, ReadOnlySpan<ushort> tint, in BiomeTintFields fields)
            {
                for (var j = 0; j < 4; j++)
                {
                    var local = QuarterCorner(dx, dz, j);
                    var (r, g, b) = (shade[j], shade[j], shade[j]);
                    if (wears.BiomeTint is { } biome)
                        BiomeTint.Shade(shade[j], fields.Field(biome.Palette).Sample(x + local.X, z + local.Z), out r, out g, out b);
                    quad[j] = new Vertex(cell + local, r, g, b, 255, ChunkFaceTables.CropUv(Up, local), tile, sun[j], block[j],
                        CubeFaces[Up].normal, tint: tint[j], biomeTint: wears.BiomeTint != null);
                }
            }
        }
    }

    // The directions something lies in, sorted into order from the bottom up: by rank, then as the positions decide
    private static int DrawOrder(ReadOnlySpan<ushort> lying, (int X, int Y, int Z) world, Span<int> order)
    {
        var count = 0;
        for (var way = 0; way < Around.Length; way++)
        {
            if (lying[way] == BlockType.Air) continue;
            var at = count++;
            for (; at > 0 && Under(way, order[at - 1], lying, world); at--) order[at] = order[at - 1];
            order[at] = way;
        }
        return count;
    }

    private static bool Under(int way, int other, ReadOnlySpan<ushort> lying, (int X, int Y, int Z) world)
    {
        var (rank, otherRank) = (BlockType.ById[lying[way]]!.SpreadRank, BlockType.ById[lying[other]]!.SpreadRank);
        return rank != otherRank ? rank < otherRank : Outranks(Beside(world, other), Beside(world, way));
    }

    private static (int X, int Y, int Z) Beside((int X, int Y, int Z) cell, int way) =>
        (cell.X + Around[way].X, cell.Y, cell.Z + Around[way].Z);

    /// <summary>Whether the block at world cell <paramref name="a"/> lies on a different one of its own rank at
    /// <paramref name="b"/>: always one of the two on the other, whichever asks.</summary>
    internal static bool Outranks((int X, int Y, int Z) a, (int X, int Y, int Z) b)
    {
        var (first, second) = (Priority(a), Priority(b));
        return first != second ? first > second : a.CompareTo(b) > 0;
    }

    private static uint Priority((int X, int Y, int Z) cell)
    {
        var hash = unchecked((uint)cell.X * 0x9E3779B1u ^ (uint)cell.Y * 0x85EBCA77u ^ (uint)cell.Z * 0xC2B2AE3Du);
        hash = unchecked((hash ^ hash >> 15) * 0x2C1B3C6Du);
        hash = unchecked((hash ^ hash >> 12) * 0x297A2D39u);
        return hash ^ hash >> 15;
    }

    // Corner j (CubeFaces order) of the top's quarter in that half along x and z (0 or 1), in the cell
    private static Vector3 QuarterCorner(int dx, int dz, int j)
    {
        var corner = CubeFaces[Up].face[j];
        return new Vector3((corner.X + dx) * 0.5f, 1f, (corner.Z + dz) * 0.5f);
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

    // The block at that offset that spreads onto this type, or null. A solid block on it holds it down, be it a slab, a
    // chest or glass; a plant or a torch does not
    private static BlockType? SpreaderAt(ushort[] padded, int pIdx, int dx, int dz, BlockType type, (int X, int Y, int Z) world)
    {
        var at = pIdx + dx * PaddedSq + dz;
        if (BlockType.ById[padded[at]] is not { Spreads: true } other || other.Id == type.Id
            || other.SpreadRank < type.SpreadRank || !other.MaySpreadOnto(type.Id) || BlockType.IsSolid(padded[at + Padded]))
            return null;
        // Of one rank, the positions decide, unless only the other may lie on this one
        if (other.SpreadRank == type.SpreadRank && type.MaySpreadOnto(other.Id)
            && !Outranks((world.X + dx, world.Y, world.Z + dz), world))
            return null;
        return other;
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
