using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Rendering.Geometry;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// One face of a plain cube, ready but for its place: the vertices every quad the greedy pass merges from faces of one key
/// has, and the single cell of the per-voxel replay, so their output is identical by construction. A biome-tinted block
/// (<see cref="BlockType.BiomeTint"/>) has up to two coplanar quads: first the untinted base (grass sides: dirt) when the
/// face keeps one, then the tinted quad, whose rgb is shade * the field's tint at each corner and whose packed normal sets
/// bit 4 so the world fragment shader applies <see cref="BiomeTint.Gain"/>. The base goes first so the overlay, at
/// identical depth, wins under Lequal. The field is sampled at the chunk-local vertex position, so neighboring chunks agree.
/// </summary>
internal ref struct CubeFaceQuad
{
    private readonly int _face;
    private readonly ReadOnlySpan<byte> _shade;
    private readonly bool _hasPlain, _hasTinted;
    private readonly BiomeTintField _field;
    private VertexQuad _plain, _tinted;

    /// <summary>The corner values are in <see cref="Chunk.CubeFaces"/> order; <paramref name="shade"/> has to outlive this.</summary>
    internal CubeFaceQuad(BlockType type, int face, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun, ReadOnlySpan<float> block,
        ReadOnlySpan<ushort> lightTint, bool submerged, ushort waterSurface, in BiomeTintFields fields)
    {
        _face = face;
        _shade = shade;
        var tint = type.BiomeTint;
        var plainTile = tint == null ? type.FaceTiles[face] : tint.Base[face];
        var tintedTile = tint == null ? BiomeTintFaces.NoTile : tint.Tinted[face];
        _hasPlain = tint == null || plainTile != BiomeTintFaces.NoTile;
        _hasTinted = tintedTile != BiomeTintFaces.NoTile;
        if (_hasTinted) _field = fields.Field(tint!.Palette);

        var alpha = LeafStyle.FaceAlpha(type);
        var sway = type.Sway ? 1f : 0f;
        var normal = CubeFaces[face].normal;
        var any = new Vertex(default, 0, 0, 0, alpha, default, plainTile, 0f, 0f, normal, sway, submerged, waterSurface);
        for (var j = 0; j < 4; j++)
        {
            var corner = any.WithLight(shade[j], sun[j], block[j], lightTint[j]);
            _plain[j] = corner;
            if (!_hasTinted) continue;
            corner.Layer = tintedTile;
            _tinted[j] = corner.WithBiomeTint(0, 0, 0);
        }
    }

    /// <summary>Appends the face over <paramref name="extent"/> cells from <paramref name="origin"/>.</summary>
    internal readonly void Emit(List<Vertex> vertices, List<uint> indices, ref uint indexOffset, Vector3 origin, Vector3 extent)
    {
        var corners = CubeFaces[_face].face;
        var uvs = ChunkFaceTables.CornerUvs[_face];
        var tiles = ChunkFaceTables.TileSpan(_face, extent);
        if (_hasPlain)
        {
            var quad = QuadIndices.AddQuad(vertices, indices, ref indexOffset);
            for (var j = 0; j < quad.Length; j++)
                quad[j] = _plain[j] with { Position = origin + corners[j] * extent, Uv = uvs[j] * tiles };
        }

        if (!_hasTinted) return;
        var over = QuadIndices.AddQuad(vertices, indices, ref indexOffset);
        for (var j = 0; j < over.Length; j++)
        {
            var position = origin + corners[j] * extent;
            BiomeTint.Shade(_shade[j], _field.Sample(position.X, position.Z), out var r, out var g, out var b);
            over[j] = _tinted[j].WithBiomeTint(r, g, b) with { Position = position, Uv = uvs[j] * tiles };
        }
    }
}
