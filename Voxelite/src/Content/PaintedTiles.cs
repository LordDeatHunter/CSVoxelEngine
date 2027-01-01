using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Definitions;

namespace VoxelEngine.Content;

/// <summary>One atlas tile made at load: a gray tile in one color, over a plain one if it is a cutout.</summary>
/// <param name="Name">The tile's atlas name, which no texture file has.</param>
/// <param name="Gray">The gray tile that is painted.</param>
/// <param name="Base">The tile below it, or null when the gray one covers the whole face.</param>
/// <param name="Srgb">The color the tint's reference gray (<c>SurfaceShadingConfig.BiomeTintTextureGray</c>) comes out as.</param>
public sealed record PaintedTile(string Name, string Gray, string? Base, Vector3 Srgb);

/// <summary>
/// The tiles a biome-tinted block's icon, drop and held cube wear when no colored texture is drawn for them: the faces of
/// its <c>biomeTint</c> with a <c>paints</c>, in its <c>itemColor</c>. Collected during <see cref="ContentRegistry.Load"/>;
/// <see cref="VoxelEngine.Graphics.TextureAtlas"/> paints them behind the textures' own tiles. Read-only after load.
/// </summary>
public static class PaintedTiles
{
    private static readonly List<PaintedTile> Tiles = [];

    /// <summary>Every painted tile, in block file-name order.</summary>
    public static IReadOnlyList<PaintedTile> All => Tiles;

    internal static void Collect(BlockDefinition.BiomeTintDefinition tint, string path)
    {
        foreach (var (name, face) in tint.Faces ?? [])
        {
            if (face.Paints is not { } paints) continue;
            if (tint.ItemColor is not { Length: 3 } color || Array.Exists(color, c => c is not (>= 0f and <= 255f)))
                throw new InvalidOperationException(
                    $"Block '{path}' biomeTint face '{name}' sets 'paints', which needs an itemColor of three numbers in 0..255.");
            if (face.Overlay != null && face.Base == null)
                throw new InvalidOperationException(
                    $"Block '{path}' biomeTint face '{name}' paints an overlay without a 'base' to paint it on.");
            if (Tiles.Exists(t => t.Name == paints))
                throw new InvalidOperationException($"Block '{path}' paints the tile '{paints}', which is painted already.");
            Tiles.Add(new PaintedTile(paints, (face.Tile ?? face.Overlay)!, face.Base,
                new Vector3(color[0], color[1], color[2]) / 255f));
        }
    }

    internal static void Reset() => Tiles.Clear();
}
