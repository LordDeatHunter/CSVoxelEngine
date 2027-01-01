using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Effects.Climate;
using VoxelEngine.Effects.Surfaces;
using VoxelEngine.Graphics;

namespace VoxelEngine.Map;

/// <summary>How the map treats a block: seen through, a solid top, a fluid it looks down into, or a thin cover lying on
/// the ground (snow, a wheat field), painted like a top but never taken for rock.</summary>
public enum MapCellKind : byte
{
    Clear,
    Solid,
    Fluid,
    Cover,
}

/// <summary>
/// Each block's map color: the mean of its top face's atlas tile (<see cref="TextureAtlas.TileMeanLinear"/>), in
/// linear RGB. A block whose top is biome tinted (grass, leaves) keeps its tinted tile's mean and the palette, and
/// the scanner multiplies in the column's tint as the mesh does. A burning fluid (lava) takes the color the world shader
/// shows it in (<see cref="LavaGlow.ShownLinear"/>), not its stored tile's. Air and everything neither solid nor fluid (plants,
/// torches) is <see cref="MapCellKind.Clear"/>: the map shows the ground under it. A block that piles up in layers until
/// it is solid (<see cref="BlockType.StackSolidStateById"/>, snow) is a <see cref="MapCellKind.Cover"/> at any depth, and so is a plant
/// dense enough to hide its ground (<see cref="BlockType.FarTop"/>, a wheat field), in its own far tile's color. Rebuilt whenever the block
/// registry or the atlas is replaced (a new content load), so tests and the game always read the live content. GL-free.
/// </summary>
public static class MapColors
{
    private static BlockType?[]? _builtFor;
    private static int _builtLayers;
    private static Vector3[] _color = [];
    private static MapCellKind[] _kind = [];
    private static BiomeTintPalette?[] _palette = [];

    /// <summary>How the map treats block <paramref name="id"/>.</summary>
    public static MapCellKind KindOf(ushort id)
    {
        var kinds = Kinds;
        return id < kinds.Length ? kinds[id] : MapCellKind.Clear;
    }

    /// <summary>How the map treats each block, by id; an id past the end is <see cref="MapCellKind.Clear"/>.</summary>
    public static ReadOnlySpan<MapCellKind> Kinds
    {
        get
        {
            EnsureBuilt();
            return _kind;
        }
    }

    /// <summary>Block <paramref name="id"/>'s top color in linear RGB, before any biome tint.</summary>
    public static Vector3 ColorOf(ushort id)
    {
        EnsureBuilt();
        return id < _color.Length ? _color[id] : Vector3.Zero;
    }

    /// <summary>The palette block <paramref name="id"/>'s top is tinted by, or null when it is drawn as is.</summary>
    public static BiomeTintPalette? PaletteOf(ushort id)
    {
        EnsureBuilt();
        return id < _palette.Length ? _palette[id] : null;
    }

    private static void EnsureBuilt()
    {
        var blocks = BlockType.ById;
        if (ReferenceEquals(blocks, _builtFor) && _builtLayers == TextureAtlas.LayerCount) return;

        var means = TextureAtlas.TileMeanLinear;
        var color = new Vector3[blocks.Length];
        var kind = new MapCellKind[blocks.Length];
        var palette = new BiomeTintPalette?[blocks.Length];
        for (var id = 0; id < blocks.Length; id++)
        {
            if (blocks[id] is not { } type || id == BlockType.Air) continue;
            kind[id] = BlockType.IsFluid((ushort)id) ? MapCellKind.Fluid
                : BlockType.IsSolid((ushort)id) ? MapCellKind.Solid
                : BlockType.StackSolidStateById[id] != 0 || type.FarTop != null ? MapCellKind.Cover
                : MapCellKind.Clear;
            if (kind[id] == MapCellKind.Clear) continue;

            var tile = type.FarTop ?? (type.FaceTiles.Length > 4 ? type.FaceTiles[4] : BiomeTintFaces.NoTile);
            if (type.BiomeTint is { } tint && tint.Tinted[4] != BiomeTintFaces.NoTile)
            {
                tile = tint.Tinted[4];
                palette[id] = tint.Palette;
            }
            color[id] = tile < means.Count ? TopMean(means, tile) : Vector3.Zero;
            // Lava is not shown as its tile is stored: the world shader makes it glow, and so does the map
            if (BurningFluid.Is((ushort)id)) color[id] = LavaGlow.ShownLinear(color[id]);
        }

        // A block with fluid in its cell is that fluid from above (a flooded water wheel in a river)
        for (var id = 0; id < blocks.Length; id++)
        {
            if (!FloodedBlocks.IsFlooded((ushort)id)) continue;
            var fluid = BlockType.SubmergedInById[id];
            (color[id], kind[id], palette[id]) = (color[fluid], kind[fluid], palette[fluid]);
        }

        _color = color;
        _kind = kind;
        _palette = palette;
        _builtFor = blocks;
        _builtLayers = TextureAtlas.LayerCount;
    }

    /// <summary>The mean color of top tile <paramref name="tile"/>: the tile's own, or for a spritesheet whose frame is
    /// a pattern of several blocks (the lava) the mean over the whole first frame, since any one of its blocks may be
    /// mostly rock or mostly glow.</summary>
    private static Vector3 TopMean(IReadOnlyList<Vector3> means, int tile)
    {
        if (TextureSheetRegistry.TryGet(TextureAtlas.TileNames[tile]) is not { LayersPerFrame: > 1 } sheet) return means[tile];
        var sum = Vector3.Zero;
        for (var layer = 0; layer < sheet.LayersPerFrame; layer++) sum += means[tile + layer];
        return sum / sheet.LayersPerFrame;
    }

    /// <summary>Packs a linear color as the sRGB RGBA bytes a map tile stores (little-endian R first, see
    /// <c>Rgba.Pack</c>).</summary>
    public static uint Pack(Vector3 linear) =>
        (uint)(ColorSpace.LinearToSrgbByte(linear.X) | (ColorSpace.LinearToSrgbByte(linear.Y) << 8)
               | (ColorSpace.LinearToSrgbByte(linear.Z) << 16) | (255 << 24));

    /// <summary>Packs an sRGB byte triple as an opaque tile texel.</summary>
    public static uint Pack((byte R, byte G, byte B) srgb) => (uint)(srgb.R | (srgb.G << 8) | (srgb.B << 16) | (255 << 24));
}
