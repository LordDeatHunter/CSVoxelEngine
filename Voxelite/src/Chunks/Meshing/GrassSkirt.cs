using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Data;
using VoxelEngine.Effects.Climate;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Chunks.Meshing;

/// <summary>
/// The long blades hanging off a turf block (<see cref="BlockType.HasSkirt"/>): in front of each open side, one quad that
/// starts at the block's top edge and swings out <see cref="SurfaceShadingConfig.GrassSkirtDegrees"/> from it, over the
/// ordinary side texture. It takes the side's own corner values and the block's biome color if it has one, is lit by its own slope,
/// is drawn from both sides and never merges. Its tile is a fringe slice (<see cref="BlockType.IsFringeLayer"/>), so <see cref="ShadowCasterMesh"/>
/// lays it out with the leaf fringe fins and <see cref="FringeDistance"/> leaves it off far chunks. Both mesh paths call
/// <see cref="Emit"/> with the face's own values, so their output stays identical.
/// </summary>
internal static class GrassSkirt
{
    /// <summary>How far the skirt's lower edge stands out of the side, in blocks.</summary>
    internal static readonly float ReachBlocks =
        SurfaceShadingConfig.GrassSkirtLength * MathF.Sin(SurfaceShadingConfig.GrassSkirtDegrees * MathF.PI / 180f);

    /// <summary>How far below the block's top the skirt's lower edge hangs, in blocks.</summary>
    internal static readonly float DropBlocks =
        SurfaceShadingConfig.GrassSkirtLength * MathF.Cos(SurfaceShadingConfig.GrassSkirtDegrees * MathF.PI / 180f);

    /// <summary>Whether a skirt hangs over side <paramref name="f"/> of <paramref name="type"/>, whose neighbor there is
    /// <paramref name="neighbor"/> in state <paramref name="neighborState"/>: only over an open side, neither under a
    /// fluid nor behind a block that closes the space the blades hang in. The fast leaf style (<see cref="LeafStyle.Fast"/>)
    /// hangs none at all.</summary>
    internal static bool Hangs(BlockType type, int f, ushort neighbor, byte neighborState) =>
        type.HasSkirt && LeafStyle.GrowsFringe && ChunkMesher.FaceAxis[f] != 1 && !BlockType.HoldsFluid(neighbor)
        && !BlockShape.ClosesUpperSide(neighbor, neighborState, CubeFaces[f].normal);

    /// <summary>
    /// Emits the skirt over side <paramref name="f"/> of the cell at chunk-local (<paramref name="x"/>,
    /// <paramref name="y"/>, <paramref name="z"/>), lit with the side's corner values (<see cref="CubeFaces"/> order): the
    /// upper edge takes the upper corners', the lower edge what the side has at that height.
    /// </summary>
    internal static void Emit(List<Vertex> vertices, List<uint> indices, ref uint indexOffset,
        BlockType type, int f, int x, int y, int z, ReadOnlySpan<byte> shade, ReadOnlySpan<float> sun,
        ReadOnlySpan<float> block, ReadOnlySpan<ushort> lightTint, in BiomeTintFields fields)
    {
        var (normal, corners) = CubeFaces[f];
        var cell = new Vector3(x, y, z);
        // The blades lean back under the sky, so they catch more of its light than the side behind them
        var slope = Vector3.Normalize(normal * DropBlocks + Vector3.UnitY * ReachBlocks);
        Span<Vertex> quad = stackalloc Vertex[4];
        for (var j = 0; j < 4; j++)
        {
            var corner = corners[j];
            var upper = corner.Y > 0.5f;
            // A side's corners run bottom, top, top, bottom, so the one straight above or below j is j ^ 1
            var above = upper ? j : j ^ 1;
            var t = upper ? 0f : DropBlocks;
            var gray = (byte)MathF.Round(shade[above] + (shade[j] - shade[above]) * t);

            var position = cell + corner with { Y = 1f - t };
            if (!upper) position += normal * ReachBlocks;
            var facePoint = cell + corner;
            var (r, g, b) = (gray, gray, gray);
            if (type.BiomeTint is { } biome)
                BiomeTint.Shade(gray, fields.Field(biome.Palette).Sample(facePoint.X, facePoint.Z), out r, out g, out b);
            var uv = ChunkFaceTables.CropUv(f, corner with { Y = upper ? 1f : 1f - SurfaceShadingConfig.GrassSkirtLength });
            quad[j] = new Vertex(position, r, g, b, 255, uv, type.SkirtTile,
                sun[above] + (sun[j] - sun[above]) * t, block[above] + (block[j] - block[above]) * t, normal,
                tint: lightTint[j], biomeTint: type.BiomeTint != null);
            quad[j].SetModelNormal(slope);
        }

        LeafFringe.EmitBothSides(vertices, indices, ref indexOffset, quad);
    }
}
