using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// What grows out of a block's open faces (<see cref="BlockType.Cluster"/>): the spikes of a crystal block or the rocks of
/// an ore, rolled by <see cref="ClusterGrowth"/>. The cluster is a pure hash of the world cell and the face, so it
/// survives every remesh and neighbors differ. It stays inside the cell in front of its face
/// (<see cref="SurfaceShadingConfig.ClusterHalfSpan"/>), so only that one cell decides whether it grows
/// (<see cref="Grows"/>) and nothing beside it is pierced. Both mesh paths call <see cref="Emit"/> with the face's own
/// corner values, so their output stays identical. Cosmetic only: hitboxes, collision and light never see it.
/// </summary>
internal static class FaceCluster
{
    // The facet tile's strips, from turned to the light to in shadow, and the light they are painted for: up and to the
    // left, as on the block's own tile
    private const int Strips = 4;
    private static readonly Vector3 PaintedLight = Vector3.Normalize(new Vector3(-0.55f, 0.75f, 0.35f));

    private const ulong ItemSalt = 0x4352595354414CUL; // "CRYSTAL"

    /// <summary>
    /// Whether the face of <paramref name="type"/> toward <paramref name="neighbor"/> grows its cluster: only into a cell
    /// that holds nothing but air or a fluid. Any other block has taken the cell, a slab, a torch or a kelp stalk as
    /// much as a full cube, and the pieces would stick through it.
    /// </summary>
    internal static bool Grows(BlockType type, ushort neighbor) =>
        type.HasCluster && (neighbor == BlockType.Air || BlockType.IsFluid(neighbor));

    /// <summary>
    /// Emits the cluster on face <paramref name="f"/> of the cell at chunk-local <paramref name="cell"/>, which is
    /// <paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/> in the world. Each vertex takes its
    /// light and ambient occlusion from where it stands over the face, between the face's own corner values
    /// (<see cref="Chunk.CubeFaces"/> order), and the occlusion lets go toward a
    /// spike's tip, while a rock is too low to leave it. A cluster under a fluid carries the face's
    /// <paramref name="waterSurface"/> (0 on dry ground), whose bits a dry facet uses for its exact normal.
    /// </summary>
    internal static void Emit(List<Vertex> vertices, List<uint> indices, ref uint indexOffset, BlockType type, int f,
        Vector3 cell, int worldX, int worldY, int worldZ, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
        ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, ushort waterSurface)
    {
        var frame = new ClusterFrame(f);
        Span<ClusterPiece> pieces = stackalloc ClusterPiece[ClusterGrowth.PiecesMax];
        var count = ClusterGrowth.Grow(type.Cluster, HashOf(worldX, worldY, worldZ, f), pieces);
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        Span<float> open = stackalloc float[4];
        // The corner shades carry the face's own brightness; a facet has its own
        for (var j = 0; j < 4; j++)
            open[j] = shade[j] / (float)ChunkFaceTables.ShadeLut[(f << 2) | 3];
        var submerged = waterSurface != 0;

        Span<ClusterPiece.Edge> edgesOfPiece = stackalloc ClusterPiece.Edge[ClusterGrowth.SidesMax];
        foreach (var piece in pieces[..count])
        {
            var edges = piece.Edges(edgesOfPiece);
            for (var facet = 0; facet < piece.FacetCount; facet++)
            {
                var normal = frame.Direction(piece.Facet(facet, edges, corners, uvs));
                var brightness = Brightness(normal);
                var strip = StripOf(normal);
                var any = new Vertex(default, 0, 0, 0, 255, default, type.ClusterTile, 0f, 0f, normal, submerged: submerged,
                    waterSurface: waterSurface);
                if (!submerged) any.SetModelNormal(normal);
                var quad = QuadIndices.AddQuad(vertices, indices, ref indexOffset);
                for (var j = 0; j < quad.Length; j++)
                {
                    var over = new Vector2(corners[j].X + 0.5f, corners[j].Y + 0.5f);
                    var tip = MathUtils.Clamp01(corners[j].Z / (piece.Length * piece.Axis.Z));
                    var openHere = Bilinear(open, over);
                    var lit = (byte)(255f * brightness * MathUtils.Lerp(openHere * SurfaceShadingConfig.ClusterRootShade,
                        piece.HasFlatTop ? openHere : 1f, tip));
                    quad[j] = any.WithLight(lit, Bilinear(sun, over), Bilinear(block, over), lightTint[NearestCorner(over)])
                        with { Position = cell + frame.Position(corners[j]), Uv = TileUv(piece, facet, strip, uvs[j]) };
                }
            }
        }
    }

    /// <summary>
    /// A random point of the crystals on face <paramref name="f"/> of the world cell, from the cell's own corner: the tip
    /// of one of the spikes <see cref="Emit"/> grew there or, past <paramref name="tipShare"/>, a point along an edge
    /// toward a tip.
    /// </summary>
    internal static Vector3 SparklePoint(int f, int worldX, int worldY, int worldZ, Random random, float tipShare)
    {
        var frame = new ClusterFrame(f);
        Span<ClusterPiece> pieces = stackalloc ClusterPiece[ClusterGrowth.PiecesMax];
        var count = ClusterGrowth.Grow(ClusterShape.Spikes, HashOf(worldX, worldY, worldZ, f), pieces);
        var piece = pieces[random.Next(count)];
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        var edges = piece.Edges(stackalloc ClusterPiece.Edge[ClusterGrowth.SidesMax]);
        // The last facets of a spike reach its tip
        var tip = random.NextSingle() < tipShare;
        piece.Facet(tip ? piece.FacetCount - 1 : random.Next(piece.FacetCount), edges, corners, uvs);
        var along = tip ? 1f : MathUtils.Lerp(SurfaceShadingConfig.CrystalShoulderShare * 0.6f, 1f, random.NextSingle());
        return frame.Position(Vector3.Lerp(corners[0], corners[3], along));
    }

    /// <summary>
    /// The clusters of the block's item (icon, drop, hand), on all six sides of its cell. Spikes are shorter than the
    /// world's by <see cref="SurfaceShadingConfig.CrystalItemScale"/>, rocks are low enough as they are. Opposite sides
    /// grow the same cluster, so the shape spins about the middle of its cube.
    /// </summary>
    internal static List<BakedQuad> ItemQuads(BlockType type)
    {
        var quads = new List<BakedQuad>();
        Span<ClusterPiece> pieces = stackalloc ClusterPiece[ClusterGrowth.PiecesMax];
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        Span<ClusterPiece.Edge> edgesOfPiece = stackalloc ClusterPiece.Edge[ClusterGrowth.SidesMax];
        var scale = type.Cluster == ClusterShape.Spikes ? SurfaceShadingConfig.CrystalItemScale : 1f;
        for (var f = 0; f < 6; f++)
        {
            var frame = new ClusterFrame(f);
            var count = ClusterGrowth.Grow(type.Cluster, SplitMix64.Mix(ItemSalt + (ulong)(f / 2)), pieces);
            foreach (var piece in pieces[..count])
            {
                var small = piece with { Length = piece.Length * scale };
                var edges = small.Edges(edgesOfPiece);
                for (var facet = 0; facet < small.FacetCount; facet++)
                {
                    var normal = frame.Direction(small.Facet(facet, edges, corners, uvs));
                    var strip = StripOf(normal);
                    var positions = new Vector3[4];
                    var tileUvs = new Vector2[4];
                    for (var j = 0; j < 4; j++)
                    {
                        positions[j] = frame.Position(corners[j]);
                        tileUvs[j] = TileUv(small, facet, strip, uvs[j]);
                    }
                    quads.Add(new BakedQuad(positions, tileUvs, normal, Vertex.EncodeNormal(normal), CullFace: -1,
                        IsFullFace: false, Shade: true, type.ClusterTile));
                }
            }
        }
        return quads;
    }

    // The baked brightness of a facet: the six faces' own (ChunkFaceTables.FaceBrightness), weighted by how much it
    // faces each axis
    private static float Brightness(Vector3 normal)
    {
        var faces = ChunkFaceTables.FaceBrightness;
        return normal.X * normal.X * faces[normal.X < 0f ? 2 : 3]
               + normal.Y * normal.Y * faces[normal.Y < 0f ? 5 : 4]
               + normal.Z * normal.Z * faces[normal.Z < 0f ? 0 : 1];
    }

    private static int StripOf(Vector3 normal) => Vector3.Dot(normal, PaintedLight) switch
    {
        > 0.45f => 0,
        > 0.05f => 1,
        > -0.4f => 2,
        _ => Strips - 1,
    };

    // Where a facet reads its tile. A spike's strips fill the tile from the top; a rock's fill the lower half, under the
    // two patches of its flat top, one for the lit strips and one for the dark ones
    private static Vector2 TileUv(in ClusterPiece piece, int facet, int strip, Vector2 uv)
    {
        if (piece.IsTop(facet)) return new Vector2(strip < Strips / 2 ? 0.25f : 0.75f, 0.25f) + uv;
        return new Vector2((strip + 0.5f) / Strips + uv.X, piece.HasFlatTop ? 0.5f + uv.Y : uv.Y);
    }

    // Corner 1 lies along the face's first edge from corner 0, corner 3 along its second
    private static float Bilinear(ReadOnlySpan<float> corners, Vector2 over)
    {
        var u = MathUtils.Clamp01(over.X);
        var v = MathUtils.Clamp01(over.Y);
        return MathUtils.Lerp(MathUtils.Lerp(corners[0], corners[1], u), MathUtils.Lerp(corners[3], corners[2], u), v);
    }

    private static int NearestCorner(Vector2 over) =>
        over.Y < 0.5f ? over.X < 0.5f ? 0 : 1 : over.X < 0.5f ? 3 : 2;

    private static ulong HashOf(int x, int y, int z, int f) =>
        SplitMix64.Mix(((ulong)(uint)x * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)y * 0xC2B2AE3D27D4EB4FUL)
                       ^ ((ulong)(uint)z * 0x165667B19E3779F9UL) ^ ((ulong)(f + 1) * 0xD6E8FEB86659FD93UL));
}
