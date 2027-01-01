using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;
using VoxelEngine.Saves;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.Chunks.Sources;

/// <summary>
/// An <see cref="IWorldSource"/> that supplies every column from a <see cref="TestWorldLayout"/> instead of
/// worldgen: a void (or an endless flat floor), a pad to stand on and the layout's shapes. It is the profiling
/// scenarios' world (a scenario's <c>testWorld</c> object), so a capture measures one feature, a big pool, a
/// forest, a crowd of mobs, alone. Every cell is a pure function of its position and the layout, which is
/// immutable after construction, so the generation workers, the mesh builds, the LodGen threads and the main
/// thread read it at once. Water in a column reports that column's water level, so a pool dug into the floor
/// lies still like a worldgen lake instead of waking as poured water.
/// </summary>
public sealed class TestWorldSource : IWorldSource
{
    /// <summary>The height a column with no solid cell reports, far below anything a scenario builds.</summary>
    public const int VoidHeight = -1024;

    private const int ColumnArea = Chunk.Size * Chunk.Size;

    // A supplied chunk with nothing in it; RestoreFrom only copies from it
    private static readonly ChunkSnapshot Empty = new(ChunkBlocks.Air, state: null, playerPlaced: null);

    private readonly TestWorldLayout _layout;
    private readonly ushort _floorBlock;
    private readonly ushort _floorFill;
    private readonly ushort _padBlock;
    private readonly ushort[] _shapeBlocks;
    private readonly StructureTemplate[] _structures;
    private readonly int _floorBottom;
    // Every column no shape or pad reaches is the same, so one instance serves them all
    private readonly ColumnData _plainColumn;
    private readonly ConcurrentDictionary<(int X, int Z), ColumnData> _columns = new();

    /// <summary>Builds the source, resolving every block name; throws <see cref="InvalidOperationException"/>
    /// naming an unknown one. Needs the content registry loaded.</summary>
    public TestWorldSource(TestWorldLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        _layout = layout;
        _floorBlock = Resolve(layout.FloorBlock, "floor.block");
        _floorFill = Resolve(layout.FloorFill, "floor.fill");
        _padBlock = Resolve(layout.PadBlock, "padBlock");
        _shapeBlocks = new ushort[layout.Shapes.Count];
        for (var i = 0; i < _shapeBlocks.Length; i++)
            _shapeBlocks[i] = Resolve(layout.Shapes[i].Block, $"shapes[{i}].block");
        _structures = layout.Structures.Select(ResolveStructure).ToArray();
        _floorBottom = layout.FloorTop is { } top ? top - layout.FloorThickness + 1 : int.MaxValue;
        _plainColumn = BuildColumn(int.MinValue, int.MinValue);
    }

    /// <summary>The layout this source builds.</summary>
    public TestWorldLayout Layout => _layout;

    /// <inheritdoc/>
    public bool DrawsFarLod => _layout.FarLod;

    /// <summary>The spawn eye: standing on the ground of the origin column (the pad, in a void), the eye
    /// <paramref name="eyeHeight"/> above the feet.</summary>
    public Vector3 SpawnEye(float eyeHeight) =>
        new(0.5f, GetColumn(0, 0).Heights[VoxelCoords.ColumnIndex(0, 0)] + 1 + eyeHeight, 0.5f);

    /// <inheritdoc/>
    public bool Supplies(int chunkX, int chunkZ) => true;

    /// <inheritdoc/>
    public ColumnData GetColumn(int chunkX, int chunkZ)
    {
        if (!Reaches(chunkX, chunkZ)) return _plainColumn;
        return _columns.GetOrAdd((chunkX, chunkZ), static (key, self) => self.BuildColumn(key.X, key.Z), this);
    }

    /// <summary>The block the layout puts at cell (<paramref name="x"/>, <paramref name="y"/>,
    /// <paramref name="z"/>): the last structure writing it, else the last shape holding it, else the pad, else the
    /// floor, else air.</summary>
    public ushort BlockAt(int x, int y, int z)
    {
        for (var i = _structures.Length - 1; i >= 0; i--)
        {
            var (placed, template) = (_layout.Structures[i], _structures[i]);
            var (lx, ly, lz) = (x - placed.Origin.X, y - placed.Origin.Y, z - placed.Origin.Z);
            if ((uint)lx >= (uint)template.Size || (uint)ly >= (uint)template.Height || (uint)lz >= (uint)template.Size) continue;
            var cell = template.CellAt(placed.Turns, lx, ly, lz);
            if (cell >= 0) return StructureCell.BlockOf(cell);
        }
        var shapes = _layout.Shapes;
        for (var i = shapes.Count - 1; i >= 0; i--)
            if (shapes[i].Contains(x, y, z))
                return _shapeBlocks[i];
        if (_layout.Pad is { } pad && pad == (x, y, z)) return _padBlock;
        if (_layout.FloorTop is { } top && y <= top && y >= _floorBottom)
            return y == top ? _floorBlock : _floorFill;
        return BlockType.Air;
    }

    /// <inheritdoc/>
    public void Fill(Chunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        var x0 = MathUtils.FloorToInt(chunk.WorldMin.X);
        var y0 = chunk.LowerBoundY;
        var z0 = MathUtils.FloorToInt(chunk.WorldMin.Z);
        var min = (x0, y0, z0);
        var max = (x0 + Chunk.SizeMask, y0 + Chunk.SizeMask, z0 + Chunk.SizeMask);
        var column = GetColumn(MathUtils.FloorToInt(chunk.Position.X), MathUtils.FloorToInt(chunk.Position.Z));

        ushort[]? blocks = null;
        // Only a layout with a state somewhere pays for the plane
        byte[]? states = null;
        if (_layout.FloorTop is { } top)
        {
            for (var y = Math.Max(_floorBottom, y0); y <= Math.Min(top, y0 + Chunk.SizeMask); y++)
            {
                blocks ??= new ushort[Chunk.BlockCount];
                var id = y == top ? _floorBlock : _floorFill;
                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                    blocks[Chunk.Idx(x, y - y0, z)] = id;
            }
        }

        if (_layout.Pad is { } pad && InBox(pad, min, max))
        {
            blocks ??= new ushort[Chunk.BlockCount];
            blocks[Chunk.Idx(pad.X - x0, pad.Y - y0, pad.Z - z0)] = _padBlock;
        }

        var shapes = _layout.Shapes;
        for (var i = 0; i < shapes.Count; i++)
        {
            var shape = shapes[i];
            if (!shape.Overlaps(min, max)) continue;
            blocks ??= new ushort[Chunk.BlockCount];
            if (shape.State != 0) states ??= new byte[Chunk.BlockCount];
            StampShape(blocks, states, shape, _shapeBlocks[i], min, max);
        }

        for (var i = 0; i < _structures.Length; i++)
        {
            var (placed, template) = (_layout.Structures[i], _structures[i]);
            if (!Overlaps(placed, template, min, max)) continue;
            blocks ??= new ushort[Chunk.BlockCount];
            StructureStamper.Stamp(blocks, ref states, x0, y0, z0, template, placed.Turns, placed.Origin.X, placed.Origin.Y,
                placed.Origin.Z, int.MinValue, int.MaxValue);
        }

        chunk.RestoreFrom(blocks == null ? Empty : new ChunkSnapshot(blocks, states, playerPlaced: null), column);
    }

    /// <inheritdoc/>
    public bool IsReady(int chunkX, int chunkZ) => true;

    /// <inheritdoc/>
    public bool TryGet(int chunkX, int chunkZ, out ColumnTerrain terrain)
    {
        var column = GetColumn(chunkX, chunkZ);
        terrain = ColumnTerrain.Of(column);
        return true;
    }

    private static void StampShape(ushort[] blocks, byte[]? states, TestWorldShape shape, ushort id,
        (int X, int Y, int Z) min, (int X, int Y, int Z) max)
    {
        var xa = Math.Max(shape.Min.X, min.X);
        var xb = Math.Min(shape.Max.X, max.X);
        var ya = Math.Max(shape.Min.Y, min.Y);
        var yb = Math.Min(shape.Max.Y, max.Y);
        var za = Math.Max(shape.Min.Z, min.Z);
        var zb = Math.Min(shape.Max.Z, max.Z);
        for (var x = xa; x <= xb; x++)
        for (var y = ya; y <= yb; y++)
        for (var z = za; z <= zb; z++)
        {
            if (!shape.Contains(x, y, z)) continue;
            var index = Chunk.Idx(x - min.X, y - min.Y, z - min.Z);
            blocks[index] = id;
            if (states != null) states[index] = shape.State;
        }
    }

    private static bool InBox((int X, int Y, int Z) cell, (int X, int Y, int Z) min, (int X, int Y, int Z) max) =>
        cell.X >= min.X && cell.X <= max.X && cell.Y >= min.Y && cell.Y <= max.Y && cell.Z >= min.Z && cell.Z <= max.Z;

    private static bool Overlaps(TestWorldStructure placed, StructureTemplate template, (int X, int Y, int Z) min,
        (int X, int Y, int Z) max) =>
        placed.Origin.X <= max.X && placed.Origin.X + template.Size > min.X
        && placed.Origin.Y <= max.Y && placed.Origin.Y + template.Height > min.Y
        && placed.Origin.Z <= max.Z && placed.Origin.Z + template.Size > min.Z;

    private static StructureTemplate ResolveStructure(TestWorldStructure placed) =>
        StructureRegistry.All.FirstOrDefault(template => template.Name == placed.Name)
        ?? throw new InvalidOperationException($"'testWorld.structures' names no structure: '{placed.Name}'.");

    // "air" is no content block, but a shape of it carves
    private static ushort Resolve(string name, string field) =>
        string.Equals(name, "air", StringComparison.OrdinalIgnoreCase) ? BlockType.Air
        : ContentRegistry.TryResolveBlock(name, out var id) ? id
        : throw new InvalidOperationException($"'testWorld.{field}' names no block: '{name}'.");

    // Whether a shape or the pad reaches into chunk column (cx, cz), which then needs a column of its own
    private bool Reaches(int chunkX, int chunkZ)
    {
        var min = (chunkX * Chunk.Size, int.MinValue, chunkZ * Chunk.Size);
        var max = (min.Item1 + Chunk.SizeMask, int.MaxValue, min.Item3 + Chunk.SizeMask);
        if (_layout.Pad is { } pad && InBox(pad, min, max)) return true;
        foreach (var shape in _layout.Shapes)
            if (shape.Overlaps(min, max))
                return true;
        for (var i = 0; i < _structures.Length; i++)
            if (Overlaps(_layout.Structures[i], _structures[i], min, max))
                return true;
        return false;
    }

    // The column's heights and water levels, read off the layout's cells; (int.MinValue, int.MinValue) builds the
    // plain column, which only the floor reaches
    private ColumnData BuildColumn(int chunkX, int chunkZ)
    {
        var heights = new int[ColumnArea];
        var water = new int[ColumnArea];
        var biomes = new Biome[ColumnArea];
        var dirtDepth = new byte[ColumnArea];
        var plain = chunkX == int.MinValue;
        var (top, bottom) = plain ? FloorRange() : VerticalRange();
        for (var lx = 0; lx < Chunk.Size; lx++)
        for (var lz = 0; lz < Chunk.Size; lz++)
        {
            var i = VoxelCoords.ColumnIndex(lx, lz);
            biomes[i] = _layout.Biome;
            dirtDepth[i] = (byte)(_layout.FloorTop != null ? _layout.FloorThickness - 1 : 0);
            heights[i] = VoidHeight;
            water[i] = TerrainGenerator.NoWater;
            if (plain)
            {
                if (_layout.FloorTop is { } floorTop) heights[i] = floorTop;
                continue;
            }

            ScanColumn(chunkX * Chunk.Size + lx, chunkZ * Chunk.Size + lz, top, bottom, out heights[i], out water[i]);
        }

        return new ColumnData(heights, dirtDepth, new float[ColumnArea], new float[ColumnArea], biomes, bed: heights,
            waterLevel: water);
    }

    // The topmost solid cell and the topmost fluid cell of world column (x, z), scanned from top down to bottom
    private void ScanColumn(int x, int z, int top, int bottom, out int height, out int waterLevel)
    {
        height = VoidHeight;
        waterLevel = TerrainGenerator.NoWater;
        for (var y = top; y >= bottom; y--)
        {
            var id = BlockAt(x, y, z);
            if (id == BlockType.Air) continue;
            if (BlockType.IsFluid(id))
            {
                if (waterLevel == TerrainGenerator.NoWater) waterLevel = y;
                continue;
            }
            if (!BlockType.IsSolid(id)) continue;
            height = y;
            return;
        }
    }

    private (int Top, int Bottom) FloorRange() =>
        _layout.FloorTop is { } top ? (top, _floorBottom) : (VoidHeight, VoidHeight);

    // The y range every non-air cell of the layout lies in
    private (int Top, int Bottom) VerticalRange()
    {
        var (top, bottom) = _layout.FloorTop is { } floorTop ? (floorTop, _floorBottom) : (int.MinValue, int.MaxValue);
        if (_layout.Pad is { } pad)
        {
            top = Math.Max(top, pad.Y);
            bottom = Math.Min(bottom, pad.Y);
        }
        foreach (var shape in _layout.Shapes)
        {
            top = Math.Max(top, shape.Max.Y);
            bottom = Math.Min(bottom, shape.Min.Y);
        }
        for (var i = 0; i < _structures.Length; i++)
        {
            top = Math.Max(top, _layout.Structures[i].Origin.Y + _structures[i].Height - 1);
            bottom = Math.Min(bottom, _layout.Structures[i].Origin.Y);
        }
        return (top, bottom);
    }
}
