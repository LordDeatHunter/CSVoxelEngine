using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The crystals on a crystal block (<see cref="BlockType.HasCrystals"/>): every open face carries a cluster of 3 to 6
/// flat-sided spikes growing into the cell in front of it, one lead spike and a ring of smaller ones leaning away from
/// it. The cluster is a pure hash of the world cell and the face, so it survives every remesh and neighbors differ. It
/// stays inside the cell in front of its face (<see cref="SurfaceShadingConfig.CrystalHalfSpan"/>), so only that one
/// cell decides whether it grows (<see cref="Grows"/>) and nothing beside it is pierced. Both mesh paths call
/// <see cref="Emit"/> with the face's own corner values, so their output stays identical. Cosmetic only: hitboxes,
/// collision and light never see it.
/// </summary>
internal static class CrystalCluster
{
    /// <summary>The most spikes one face grows.</summary>
    internal const int SpikesMax = 1 + SurfaceShadingConfig.CrystalCompanionsMax;

    private const int LeadSides = 5;
    private const int CompanionSides = 4;

    // The spike tile's strips, from turned to the light to in shadow, and the light they are painted for: up and to the
    // left, as on the block's own tile
    private const int Strips = 4;
    private static readonly Vector3 PaintedLight = Vector3.Normalize(new Vector3(-0.55f, 0.75f, 0.35f));

    private const ulong ItemSalt = 0x4352595354414CUL; // "CRYSTAL"

    /// <summary>
    /// Whether the face of <paramref name="type"/> toward <paramref name="neighbor"/> grows crystals: only into a cell
    /// that holds nothing but air or a fluid. Any other block has taken the cell, a slab, a torch or a kelp stalk as
    /// much as a full cube, and the spikes would stick through it.
    /// </summary>
    internal static bool Grows(BlockType type, ushort neighbor) =>
        type.HasCrystals && (neighbor == BlockType.Air || BlockType.IsFluid(neighbor));

    /// <summary>
    /// Emits the cluster on face <paramref name="f"/> of the cell at chunk-local <paramref name="cell"/>, which is
    /// <paramref name="worldX"/>, <paramref name="worldY"/>, <paramref name="worldZ"/> in the world. Each vertex takes its
    /// light and ambient occlusion from where it stands over the face, between the face's own corner values
    /// (<see cref="Chunk.CubeFaces"/> order), and the occlusion lets go toward the tips. A cluster under a fluid carries the
    /// face's <paramref name="waterSurface"/> (0 on dry ground), whose bits a dry facet uses for its exact normal.
    /// </summary>
    internal static void Emit(List<Vertex> vertices, List<uint> indices, ref uint indexOffset, BlockType type, int f,
        Vector3 cell, int worldX, int worldY, int worldZ, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
        ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, ushort waterSurface)
    {
        var frame = new CrystalFrame(f);
        Span<CrystalSpike> spikes = stackalloc CrystalSpike[SpikesMax];
        var count = Grow(HashOf(worldX, worldY, worldZ, f), spikes);
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        Span<float> open = stackalloc float[4];
        // The corner shades carry the face's own brightness; a facet has its own
        for (var j = 0; j < 4; j++)
            open[j] = shade[j] / (float)ChunkFaceTables.ShadeLut[(f << 2) | 3];
        var submerged = waterSurface != 0;

        foreach (var spike in spikes[..count])
        for (var facet = 0; facet < spike.FacetCount; facet++)
        {
            var normal = frame.Direction(spike.Facet(facet, corners, uvs));
            var brightness = Brightness(normal);
            var strip = StripOf(normal);
            for (var j = 0; j < 4; j++)
            {
                var over = new Vector2(corners[j].X + 0.5f, corners[j].Y + 0.5f);
                var tip = MathUtils.Clamp01(corners[j].Z / (spike.Length * spike.Axis.Z));
                var root = Bilinear(open, over) * SurfaceShadingConfig.CrystalRootShade;
                var lit = (byte)(255f * brightness * MathUtils.Lerp(root, 1f, tip));
                var vertex = new Vertex(cell + frame.Position(corners[j]), lit, lit, lit, 255, StripUv(strip, uvs[j]),
                    type.CrystalTile, Bilinear(sun, over), Bilinear(block, over), normal, submerged: submerged,
                    waterSurface: waterSurface, tint: lightTint[NearestCorner(over)]);
                if (!submerged) vertex.SetModelNormal(normal);
                vertices.Add(vertex);
            }

            indices.Add(indexOffset + 0);
            indices.Add(indexOffset + 1);
            indices.Add(indexOffset + 2);
            indices.Add(indexOffset + 0);
            indices.Add(indexOffset + 2);
            indices.Add(indexOffset + 3);
            indexOffset += 4;
        }
    }

    /// <summary>
    /// The clusters of a crystal block's item (icon, drop, hand), on all six sides of its cell and shorter than the
    /// world's by <see cref="SurfaceShadingConfig.CrystalItemScale"/>. Opposite sides grow the same cluster, so the
    /// shape spins about the middle of its cube.
    /// </summary>
    internal static List<BakedQuad> ItemQuads(BlockType type)
    {
        var quads = new List<BakedQuad>();
        Span<CrystalSpike> spikes = stackalloc CrystalSpike[SpikesMax];
        Span<Vector3> corners = stackalloc Vector3[4];
        Span<Vector2> uvs = stackalloc Vector2[4];
        for (var f = 0; f < 6; f++)
        {
            var frame = new CrystalFrame(f);
            var count = Grow(SplitMix64.Mix(ItemSalt + (ulong)(f / 2)), spikes);
            foreach (var spike in spikes[..count])
            {
                var small = spike with { Length = spike.Length * SurfaceShadingConfig.CrystalItemScale };
                for (var facet = 0; facet < small.FacetCount; facet++)
                {
                    var normal = frame.Direction(small.Facet(facet, corners, uvs));
                    var strip = StripOf(normal);
                    var positions = new Vector3[4];
                    var tileUvs = new Vector2[4];
                    for (var j = 0; j < 4; j++)
                    {
                        positions[j] = frame.Position(corners[j]);
                        tileUvs[j] = StripUv(strip, uvs[j]);
                    }
                    quads.Add(new BakedQuad(positions, tileUvs, normal, Vertex.EncodeNormal(normal), CullFace: -1,
                        IsFullFace: false, Shade: true, type.CrystalTile));
                }
            }
        }
        return quads;
    }

    /// <summary>Rolls a cluster's spikes from <paramref name="hash"/> into <paramref name="spikes"/> and returns how many
    /// there are, the lead first.</summary>
    internal static int Grow(ulong hash, Span<CrystalSpike> spikes)
    {
        var roll = 0;
        float Next() => SplitMix64.Unit(hash, roll++);
        float Between(float min, float max) => min + (max - min) * Next();

        var size = Next();
        var length = size < SurfaceShadingConfig.CrystalTallShare
            ? Between(SurfaceShadingConfig.CrystalTallLengthMin, SurfaceShadingConfig.CrystalTallLengthMax)
            : size < SurfaceShadingConfig.CrystalTallShare + SurfaceShadingConfig.CrystalMediumShare
                ? Between(SurfaceShadingConfig.CrystalMediumLengthMin, SurfaceShadingConfig.CrystalMediumLengthMax)
                : Between(SurfaceShadingConfig.CrystalLowLengthMin, SurfaceShadingConfig.CrystalLowLengthMax);
        var radius = SurfaceShadingConfig.CrystalRadiusBase + SurfaceShadingConfig.CrystalRadiusPerLength * length;
        spikes[0] = Spike(Next() * MathF.Tau, Between(0f, SurfaceShadingConfig.CrystalLeadOffsetMax),
            Between(0f, SurfaceShadingConfig.CrystalLeadLeanMax), length, radius, Next() * MathF.Tau, LeadSides);

        const int choices = SurfaceShadingConfig.CrystalCompanionsMax - SurfaceShadingConfig.CrystalCompanionsMin + 1;
        var companions = SurfaceShadingConfig.CrystalCompanionsMin + (int)(Next() * choices);
        var firstAngle = Next() * MathF.Tau;
        for (var i = 0; i < companions; i++)
        {
            // Evenly around the lead, each off its place by up to a third of the gap
            var angle = firstAngle + (i + Between(-1f, 1f) / 3f) * MathF.Tau / companions;
            spikes[i + 1] = Spike(angle,
                Between(SurfaceShadingConfig.CrystalCompanionOffsetMin, SurfaceShadingConfig.CrystalCompanionOffsetMax),
                Between(SurfaceShadingConfig.CrystalCompanionLeanMin, SurfaceShadingConfig.CrystalCompanionLeanMax),
                length * Between(SurfaceShadingConfig.CrystalCompanionLengthMin, SurfaceShadingConfig.CrystalCompanionLengthMax),
                radius * Between(SurfaceShadingConfig.CrystalCompanionRadiusMin, SurfaceShadingConfig.CrystalCompanionRadiusMax),
                Next() * MathF.Tau, CompanionSides);
        }
        return companions + 1;
    }

    // A spike rooted `offset` from the face's center toward `angle` and leaning that way by `lean` (a sine), held inside
    // the face's footprint: a lean that would carry its tip out of it is cut short
    private static CrystalSpike Spike(float angle, float offset, float lean, float length, float radius, float turn, int sides)
    {
        var (sin, cos) = MathF.SinCos(angle);
        var toward = new Vector2(cos, sin);
        var limit = new Vector2(SurfaceShadingConfig.CrystalHalfSpan - radius);
        var root = Vector2.Clamp(toward * offset, -limit, limit);
        var tip = Vector2.Clamp(root + toward * (lean * length), -limit, limit);
        var lateral = (tip - root) / length;
        var axis = new Vector3(lateral, MathF.Sqrt(1f - lateral.LengthSquared()));
        return new CrystalSpike(root, axis, length, radius, turn, sides);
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

    private static Vector2 StripUv(int strip, Vector2 uv) => new((strip + 0.5f) / Strips + uv.X, uv.Y);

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
