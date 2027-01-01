using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Climate;
using VoxelEngine.WorldGen.Sky;

namespace VoxelEngine.Map;

/// <summary>
/// Scans one chunk column into a <see cref="MapTile"/> for a <see cref="MapLayer"/>: each world column is walked down
/// from the layer's top to the first map-visible cell (<see cref="MapColors"/>), skipping all-air and unloaded chunks
/// whole, and painted with that block's color under its biome tint. A fluid darkens with the depth down to its floor;
/// a cave slice that starts inside rock reads as rock, and one that finds no floor as a pit; a cave floor darkens with
/// its depth under the slice top. Last, every texel is lit or shaded by how far it stands above or below its northern
/// neighbor (the row north of the tile comes from <c>north</c> when that tile exists), the relief a paper map draws.
/// A column that found nothing because a chunk on its way was unloaded stays unexplored (alpha 0). GL-free; main
/// thread only (one shared scratch).
/// </summary>
public static class MapColumnScanner
{
    // The open sky under the islands, where a sky column finds no island
    private static readonly (byte R, byte G, byte B) SkyVoidColor = (22, 30, 46);

    private static readonly Vector3[] Linear = new Vector3[MapTile.TexelCount];
    private static readonly bool[] Relief = new bool[MapTile.TexelCount];
    // The scanned column's chunks from the layer's bottom up: their states, and the blocks of those looked into so far
    private static MapChunkState[] _states = [];
    private static ushort[]?[] _blocks = [];
    private static bool[] _copied = [];

    /// <summary>Fills <paramref name="into"/> with chunk column (<paramref name="into"/>.ChunkX, ChunkZ) seen through
    /// <paramref name="layer"/>; <paramref name="north"/> is the same layer's tile north of it, or null. False when it
    /// found nothing to show (every texel unexplored), which leaves <paramref name="into"/> half written.</summary>
    public static bool Scan(IMapCells cells, MapLayer layer, MapTile into, MapTile? north)
    {
        var bottomCy = layer.BottomY >> Chunk.SizeShift;
        var topCy = layer.TopY >> Chunk.SizeShift;
        var span = topCy - bottomCy + 1;
        if (_states.Length < span)
        {
            _states = new MapChunkState[span];
            _blocks = new ushort[]?[span];
            _copied = new bool[span];
        }

        Array.Clear(_copied);
        var anyLoaded = false;
        for (var cy = bottomCy; cy <= topCy; cy++)
        {
            var state = cells.StateOf(into.ChunkX, cy, into.ChunkZ);
            _states[cy - bottomCy] = state;
            anyLoaded |= state != MapChunkState.Unloaded;
        }

        if (!anyLoaded) return false;
        var column = new Column(cells, layer, bottomCy, into.ChunkX, into.ChunkZ, MapColors.Kinds);
        var lowest = topCy;

        BiomeTintFields? fields = null;
        var tintChecked = false;
        for (var lz = 0; lz < MapTile.Size; lz++)
        for (var lx = 0; lx < MapTile.Size; lx++)
        {
            var i = MapTile.IndexOf(lx, lz);
            Relief[i] = false;
            var find = ScanColumn(column, lx, lz);
            into.Heights[i] = find.Height;
            lowest = Math.Min(lowest, find.LowestY >> Chunk.SizeShift);
            if (find.Texel is { } texel)
            {
                into.Texels[i] = texel;
                continue;
            }

            var color = MapColors.ColorOf(find.Block);
            if (MapColors.PaletteOf(find.Block) is { } palette)
            {
                if (!tintChecked)
                {
                    tintChecked = true;
                    fields = cells.TryTintFields(into.ChunkX, into.ChunkZ, out var found) ? found : null;
                }
                if (fields is { } f)
                    color *= f.Field(palette).Sample(lx + 0.5f, lz + 0.5f) * BiomeTint.Gain;
            }
            Linear[i] = color * find.Shade;
            Relief[i] = true;
        }

        into.LowestChunk = tintChecked && fields == null ? int.MinValue : lowest;

        for (var lz = 0; lz < MapTile.Size; lz++)
        for (var lx = 0; lx < MapTile.Size; lx++)
        {
            var i = MapTile.IndexOf(lx, lz);
            if (!Relief[i]) continue;
            var northHeight = lz > 0 ? into.Heights[i - MapTile.Size]
                : north?.Heights[MapTile.IndexOf(lx, MapTile.Size - 1)] ?? MapTile.NoHeight;
            into.Texels[i] = MapColors.Pack(Linear[i] * ReliefShade(into.Heights[i], northHeight));
        }

        return into.AnyKnown;
    }

    /// <summary>The brightness factor of a column at <paramref name="height"/> beside a northern neighbor at
    /// <paramref name="northHeight"/>: brighter standing above it, darker below, capped; 1 next to an unknown one.</summary>
    public static float ReliefShade(short height, short northHeight)
    {
        if (northHeight == MapTile.NoHeight || height == MapTile.NoHeight) return 1f;
        var steps = Math.Clamp(height - northHeight, -MapConfig.ReliefMaxSteps, MapConfig.ReliefMaxSteps);
        return 1f + steps * MapConfig.ReliefStep;
    }

    // One column's find: a block to paint (with its shade) or a ready texel (rock, pit, sky void, unexplored), and the
    // lowest cell it depends on
    private readonly record struct ColumnFind(ushort Block, short Height, float Shade, uint? Texel, int LowestY);

    // The chunk column being scanned
    private readonly ref struct Column(IMapCells cells, MapLayer layer, int bottomCy, int chunkX, int chunkZ,
        ReadOnlySpan<MapCellKind> kinds)
    {
        public readonly MapLayer Layer = layer;

        public MapChunkState StateAt(int y) => _states[(y >> Chunk.SizeShift) - bottomCy];

        // The blocks of the chunk holding y, copied the first time a cell of it is looked at
        public ReadOnlySpan<ushort> BlocksAt(int y)
        {
            var i = (y >> Chunk.SizeShift) - bottomCy;
            var blocks = _blocks[i] ??= new ushort[Chunk.BlockCount];
            if (_copied[i]) return blocks;
            cells.CopyBlocks(chunkX, y >> Chunk.SizeShift, chunkZ, blocks);
            _copied[i] = true;
            return blocks;
        }

        // An id past the table is one no block has: clear, like air
        public readonly ReadOnlySpan<MapCellKind> Kinds = kinds;

        public MapCellKind KindOf(ushort id) => id < Kinds.Length ? Kinds[id] : MapCellKind.Clear;
    }

    private static ColumnFind ScanColumn(in Column column, int lx, int lz)
    {
        var layer = column.Layer;
        // The cloud patches over the land would hide it
        var cloudless = layer.Kind == MapLayerKind.Surface;
        var sawUnloaded = false;
        var y = layer.TopY;
        while (y >= layer.BottomY)
        {
            // The part of this chunk inside the layer, down to and including floor
            var floor = Math.Max(y & ~Chunk.SizeMask, layer.BottomY);
            var state = column.StateAt(y);
            if (state != MapChunkState.Blocks)
            {
                sawUnloaded |= state == MapChunkState.Unloaded;
                y = floor - 1;
                continue;
            }

            var blocks = column.BlocksAt(y);
            var kind = MapCellKind.Clear;
            ushort id = 0;
            for (; y >= floor; y--)
            {
                id = blocks[Chunk.Idx(lx, y & Chunk.SizeMask, lz)];
                if (id == BlockType.Air || cloudless && id == CloudPatchGenerator.CloudBlock) continue;
                kind = column.KindOf(id);
                if (kind != MapCellKind.Clear) break;
            }

            if (kind == MapCellKind.Clear) continue;
            if (layer.Kind == MapLayerKind.Cave && y == layer.TopY && kind == MapCellKind.Solid)
                return new ColumnFind(BlockType.Air, (short)y, 1f, MapColors.Pack(MapConfig.RockColor), y);

            var depth = kind == MapCellKind.Fluid ? FluidDepth(column, lx, y, lz) : 0;
            var shade = MathF.Max(MapConfig.FluidMinShade, 1f - depth * MapConfig.FluidDepthDarken);
            if (layer.Kind == MapLayerKind.Cave)
                shade *= MathF.Max(MapConfig.CaveMinShade, 1f - (layer.TopY - y) * MapConfig.CaveDepthDarken);
            // A fluid's depth also depends on the cell that ended the count
            var lowest = kind == MapCellKind.Fluid ? Math.Max(y - depth - 1, layer.BottomY) : y;
            return new ColumnFind(id, (short)y, shade, null, lowest);
        }

        if (sawUnloaded) return new ColumnFind(BlockType.Air, MapTile.NoHeight, 1f, 0u, layer.BottomY);
        var empty = layer.Kind == MapLayerKind.Sky ? SkyVoidColor : MapConfig.PitColor;
        return new ColumnFind(BlockType.Air, MapTile.NoHeight, 1f, MapColors.Pack(empty), layer.BottomY);
    }

    // How many fluid cells lie under a fluid's surface, down to its floor or the depth cap: each darkens it one step
    private static int FluidDepth(in Column column, int lx, int surfaceY, int lz)
    {
        var depth = 0;
        for (var y = surfaceY - 1; y >= column.Layer.BottomY && depth < MapConfig.MaxFluidDepth; y--)
        {
            if (column.StateAt(y) != MapChunkState.Blocks) break;
            if (column.KindOf(column.BlocksAt(y)[Chunk.Idx(lx, y & Chunk.SizeMask, lz)]) != MapCellKind.Fluid) break;
            depth++;
        }

        return depth;
    }
}
