using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Funky;

namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// Folds the scorchlands' sculpted forms (<see cref="ScorchForms"/>) into one chunk column at the end of
/// <see cref="TerrainGenerator.Compute"/>, the way the funky spires fold theirs: a shard overhangs, a slab's high end
/// juts over open ground and a rock floats, so their cells go into the funky terrain's per-column bands
/// (<see cref="FunkyColumns"/>), each covered column's band starting at its ground. A lava column keeps no form cell up
/// to <see cref="ScorchConfig.LavaHeadroom"/> over its lava. <see cref="FunkyCleanup"/> then drops stray flecks (a
/// needle's broken tip) and fills the sealed pockets (the air under a rock or a slab stays open: it is lit from the sides, see
/// <see cref="ScorchConfig.OpenAirDepth"/>), and each banded column's height is
/// raised to its band's top and sealed (<see cref="FunkyColumns.Sealed"/>, so no cave opens into the gap under a
/// rock). The fill, the far LOD, skylight, trees and the map all see the forms with no hook of their own;
/// <see cref="StampMaterials"/> then turns the shards to obsidian and the slabs to basalt. The identity on every chunk
/// column no form reaches.
/// </summary>
internal static class ScorchColumns
{
    private const int Count = Chunk.Size * Chunk.Size;
    // A shard's foot runs on straight down under its base; its glass stops this far under it
    private const int ShardRootDepth = 3;

    private static readonly ushort Obsidian = ContentRegistry.RequireBlock("obsidian").Id;
    private static readonly ushort Basalt = ContentRegistry.RequireBlock("basalt").Id;

    [ThreadStatic] private static List<ScorchFormSet>? _sets;

    /// <summary>
    /// The chunk column's bands with the forms folded in: <paramref name="funky"/> itself (its arrays extended in place)
    /// or a new set, or <paramref name="funky"/> unchanged when no form reaches the chunk column. Raises the height of
    /// every column the forms touch to its band's top.
    /// </summary>
    internal static FunkyColumns? Apply(int chunkX, int chunkZ, int[] heights, int[] bed, int[] waterLevel,
        FunkyColumns? funky)
    {
        if (!ScorchStrength.Active) return funky;
        var worldX0 = chunkX * Chunk.Size;
        var worldZ0 = chunkZ * Chunk.Size;
        var sets = _sets ??= new List<ScorchFormSet>();
        sets.Clear();
        if (!ScorchForms.SetsMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, sets))
            return funky;

        var bandBase = funky?.Base ?? new int[Count];
        var solid = funky?.Solid ?? new UInt128[Count];
        var sealedColumns = funky?.Sealed ?? new bool[Count];
        var touched = false;
        for (var i = 0; i < Count; i++)
        {
            var x = worldX0 + (i >> Chunk.SizeShift);
            var z = worldZ0 + (i & Chunk.SizeMask);
            var banded = solid[i] != UInt128.Zero;
            var b = banded ? bandBase[i] : heights[i];
            var bits = UInt128.Zero;
            foreach (var set in sets)
                if (set.Meets(x, z, x, z)) bits |= set.Bits(x, z, b);
            bits = ClearLava(bits, b, bed[i], waterLevel[i]);
            if (bits == UInt128.Zero) continue;
            if (!banded) bandBase[i] = b;
            solid[i] |= bits | UInt128.One;
            sealedColumns[i] = true;
            touched = true;
        }
        if (!touched) return funky;

        var lowest = int.MaxValue;
        var highest = int.MinValue;
        for (var i = 0; i < Count; i++)
        {
            if (solid[i] == UInt128.Zero) continue;
            lowest = Math.Min(lowest, bandBase[i]);
            highest = Math.Max(highest, FunkyColumns.TopOf(bandBase[i], solid[i]));
        }
        FunkyCleanup.Clean(heights, bandBase, solid, lowest, highest, ScorchConfig.OpenAirDepth);

        for (var i = 0; i < Count; i++)
        {
            if (solid[i] == UInt128.Zero) continue;
            // The cleanup may have sealed a pocket over the lava: the lava keeps its headroom
            solid[i] = ClearLava(solid[i], bandBase[i], bed[i], waterLevel[i]) | UInt128.One;
            heights[i] = FunkyColumns.TopOf(bandBase[i], solid[i]);
        }
        return new FunkyColumns(bandBase, solid, lowest, sealedColumns);
    }

    // A fluid column (its bed under its level) keeps no band cell above its base up to LavaHeadroom over the fluid
    private static UInt128 ClearLava(UInt128 bits, int bandBase, int bed, int level)
    {
        if (bed >= level) return bits;
        var cells = level + ScorchConfig.LavaHeadroom - bandBase;
        if (cells <= 0) return bits;
        var mask = cells >= 127 ? UInt128.MaxValue : (UInt128.One << (cells + 1)) - UInt128.One;
        return bits & ~(mask & ~UInt128.One);
    }

    /// <summary>
    /// The forms' own rock in the chunk whose minimum corner is (<paramref name="worldX0"/>, <paramref name="worldY0"/>,
    /// <paramref name="worldZ0"/>): every solid cell of a shard (down to <c>ShardRootDepth</c> under its base) becomes
    /// obsidian, and every solid cell of a slab but its ash becomes basalt, so the needles read as glass and the plates
    /// as snapped basalt. Air and fluids keep theirs. Runs after the province's own stone (<see cref="Caves.BiomeStone"/>).
    /// </summary>
    internal static void StampMaterials(ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        if (!ScorchStrength.Active) return;
        var sets = _sets ??= new List<ScorchFormSet>();
        sets.Clear();
        if (!ScorchForms.SetsMeeting(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, sets))
            return;
        foreach (var set in sets)
        {
            foreach (var shard in set.Shards)
                Paint(blocks, shard, worldX0, worldY0, worldZ0, shard.BaseY - ShardRootDepth, Obsidian, keepAsh: false);
            foreach (var slab in set.Slabs)
                Paint(blocks, slab, worldX0, worldY0, worldZ0, int.MinValue, Basalt, keepAsh: true);
        }
    }

    private static void Paint<T>(ushort[] blocks, in T shape, int worldX0, int worldY0, int worldZ0, int floor, ushort block,
        bool keepAsh) where T : struct, Shapes.ISolidShape
    {
        var b = shape.Bounds;
        var x0 = Math.Max(b.MinX, worldX0);
        var x1 = Math.Min(b.MaxX, worldX0 + Chunk.Size - 1);
        var z0 = Math.Max(b.MinZ, worldZ0);
        var z1 = Math.Min(b.MaxZ, worldZ0 + Chunk.Size - 1);
        var y0 = Math.Max(Math.Max(b.MinY, floor), worldY0);
        var y1 = Math.Min(b.MaxY, worldY0 + Chunk.Size - 1);
        for (var x = x0; x <= x1; x++)
        for (var z = z0; z <= z1; z++)
        for (var y = y0; y <= y1; y++)
        {
            var i = Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0);
            var current = blocks[i];
            if (current == BlockType.Air || BlockType.IsFluid(current)) continue;
            if (keepAsh && current == TerrainGenerator.AshBlock) continue;
            if (!shape.Contains(x, y, z)) continue;
            blocks[i] = block;
        }
    }
}
