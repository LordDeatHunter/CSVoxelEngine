using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;

namespace VoxelEngine.Graphics;

/// <summary>
/// The geometry of a block's standalone copies that stand for the block rather than a cell of the world (the break
/// debris chips, the color chip, a <c>modelTint</c> plant's debris model): a unit cube wearing one tile per face, or a
/// model as baked, shaded fully unoccluded with the chunk mesher's corner order, UVs and face shade
/// (<see cref="ChunkFaceTables.BoxFaceCorners"/>, <see cref="ChunkFaceTables.CropUv"/>). A biome-tinted face wears its
/// <see cref="BiomeTintFaces"/> base quad and then its tinted quad (flagged by Vertex bit 4), whose color the plain
/// program's per-draw <c>uBiomeTint</c> sets, so one cached mesh serves every cell. GL-free; <see cref="BlockCubeCache"/>
/// uploads it.
/// </summary>
public static class BlockCubeEmitter
{
    /// <summary>
    /// Appends a unit cube with its minimum corner at <paramref name="origin"/>, face <c>f</c> wearing
    /// <paramref name="faceTiles"/>[f], or the <paramref name="biomeTint"/> tiles when given.
    /// </summary>
    public static void EmitCube(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset, Vector3 origin,
        ushort[] faceTiles, BiomeTintFaces? biomeTint = null)
    {
        for (var face = 0; face < 6; face++)
        {
            if (biomeTint is not { } bt)
            {
                EmitFace(vertices, indices, ref indexOffset, origin, face, faceTiles[face], false);
                continue;
            }

            // Base first, tinted second: the coplanar overlay wins under Lequal by draw order
            if (bt.Base[face] != BiomeTintFaces.NoTile)
                EmitFace(vertices, indices, ref indexOffset, origin, face, bt.Base[face], false);
            if (bt.Tinted[face] != BiomeTintFaces.NoTile)
                EmitFace(vertices, indices, ref indexOffset, origin, face, bt.Tinted[face], true);
        }
    }

    /// <summary>
    /// Appends <paramref name="model"/>'s quads offset by <paramref name="origin"/>, with the model's own tiles and UVs.
    /// A quad the model marks <c>shade: false</c> (a crossed plant) stays at full brightness, as the chunk mesh draws it;
    /// <paramref name="tinted"/> flags every quad biome-tinted (a <c>modelTint</c> plant's gray tile).
    /// </summary>
    public static void EmitModel(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset, BakedModel model,
        Vector3 origin, bool tinted)
    {
        foreach (var quad in model.Quads)
        {
            var shade = quad.Shade ? ChunkFaceTables.ShadeLut[(quad.Face << 2) | 3] : (byte)255;
            for (var j = 0; j < 4; j++)
                vertices.Add(new Vertex(origin + quad.Positions[j], shade, shade, shade, 255, quad.Uvs[j], quad.Tile, 1f, 0f,
                    quad.Normal, biomeTint: tinted));
            AddQuadIndices(indices, ref indexOffset);
        }
    }

    private static void EmitFace(List<Vertex> vertices, List<ushort> indices, ref ushort indexOffset, Vector3 origin,
        int face, ushort tile, bool tinted)
    {
        ChunkFaceTables.BoxFaceCorners(Vector3.Zero, Vector3.One, face, out var a, out var b, out var c, out var d);
        var shade = ChunkFaceTables.ShadeLut[(face << 2) | 3];
        var normal = Chunk.CubeFaces[face].normal;
        vertices.Add(new Vertex(origin + a, shade, shade, shade, 255, ChunkFaceTables.CropUv(face, a), tile, 1f, 0f, normal, biomeTint: tinted));
        vertices.Add(new Vertex(origin + b, shade, shade, shade, 255, ChunkFaceTables.CropUv(face, b), tile, 1f, 0f, normal, biomeTint: tinted));
        vertices.Add(new Vertex(origin + c, shade, shade, shade, 255, ChunkFaceTables.CropUv(face, c), tile, 1f, 0f, normal, biomeTint: tinted));
        vertices.Add(new Vertex(origin + d, shade, shade, shade, 255, ChunkFaceTables.CropUv(face, d), tile, 1f, 0f, normal, biomeTint: tinted));
        AddQuadIndices(indices, ref indexOffset);
    }

    // The two triangles of the quad just appended (vertices indexOffset..indexOffset + 3), in chunk winding
    private static void AddQuadIndices(List<ushort> indices, ref ushort indexOffset)
    {
        indices.Add(indexOffset);
        indices.Add((ushort)(indexOffset + 1));
        indices.Add((ushort)(indexOffset + 2));
        indices.Add(indexOffset);
        indices.Add((ushort)(indexOffset + 2));
        indices.Add((ushort)(indexOffset + 3));
        indexOffset += 4;
    }
}
