using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Cave formations: stone points hanging from cave ceilings and rising from cave floors, decided
/// per cell from a pure hash of (cell, seed) so chunks agree at borders. A ceiling cell (air under
/// solid rock) takes a stalactite, a floor cell (air over solid rock) a stalagmite, both at least
/// <see cref="WorldFeatureConfig.CaveFormationMinDepth"/> under the column's height; a
/// stalactite also drips a stalagmite onto the floor of its own column when that cell is free, so
/// the two read as a pair. Each takes the variant of the rock it hangs from or stands on
/// (sandstone, frost stone, else stone). Both blocks carry needsSupport (above and below), so mining the rock
/// they hang from or stand on pops them; the far LOD shows none.
/// </summary>
public static class CaveFormationGenerator
{
    private const ulong StalactiteStream = 0x9E3779B97F4A7C15UL;
    private const ulong StalagmiteStream = unchecked(StalactiteStream * 2);

    /// <summary>The plain stone formations, also the fallback over any rock without its own variant.</summary>
    public static readonly ushort StalactiteBlock;
    public static readonly ushort StalagmiteBlock;

    // Host rock id -> its own (stalactite, stalagmite) pair
    private static readonly Dictionary<ushort, (ushort Stalactite, ushort Stalagmite)> Variants = new();

    static CaveFormationGenerator()
    {
        StalactiteBlock = ContentRegistry.RequireBlock("stalactite").Id;
        StalagmiteBlock = ContentRegistry.RequireBlock("stalagmite").Id;
        foreach (var rock in new[] { "sandstone", "frost_stone" })
            Variants[ContentRegistry.RequireBlock(rock).Id] = (
                ContentRegistry.RequireBlock(rock + "_stalactite").Id,
                ContentRegistry.RequireBlock(rock + "_stalagmite").Id);
    }

    /// <summary>The stalactite that hangs from <paramref name="host"/>: its own variant, else stone's.</summary>
    public static ushort StalactiteFor(ushort host) =>
        Variants.TryGetValue(host, out var v) ? v.Stalactite : StalactiteBlock;

    /// <summary>The stalagmite that stands on <paramref name="host"/>: its own variant, else stone's.</summary>
    public static ushort StalagmiteFor(ushort host) =>
        Variants.TryGetValue(host, out var v) ? v.Stalagmite : StalagmiteBlock;

    /// <summary>Whether a ceiling cell (x, y, z) carries a stalactite, before the terrain checks.</summary>
    public static bool HasStalactite(int x, int y, int z)
    {
        var h = SplitMix64.Hash(x, y ^ z, WorldGenerationConfig.Seed ^ 0x5A1A);
        return (SplitMix64.Mix(h + StalactiteStream) >> 40) * (1f / (1 << 24))
               < WorldFeatureConfig.StalactiteChance;
    }

    /// <summary>Whether a floor cell (x, y, z) carries a stalagmite, before the terrain checks.</summary>
    public static bool HasStalagmite(int x, int y, int z)
    {
        var h = SplitMix64.Hash(x, y ^ z, WorldGenerationConfig.Seed ^ 0x5A1A);
        return (SplitMix64.Mix(h + StalagmiteStream) >> 40) * (1f / (1 << 24))
               < WorldFeatureConfig.StalagmiteChance;
    }

    /// <summary>
    /// Stamps every formation this chunk holds: a stalactite on a hashed ceiling cell, a
    /// stalagmite on a hashed floor cell, and a stalagmite under a stalactite's own drip point
    /// (the first solid cell below it in its column, its own cell free). Runs on a generation
    /// worker thread after the carvers and the water, so a flooded cave stays bare.
    /// </summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var height = column.CarveTop((x << Chunk.SizeShift) | z);
            var top = Math.Min(height - WorldFeatureConfig.CaveFormationMinDepth,
                worldY0 + Chunk.Size - 2);
            for (var y = top; y >= worldY0; y--)
            {
                var ly = y - worldY0;
                if (ly <= 0) break;
                var i = Chunk.Idx(x, ly, z);
                if (blocks[i] != BlockType.Air) continue;

                var ceiling = BlockType.IsSolid(blocks[i + Chunk.Size]);
                var floor = BlockType.IsSolid(blocks[i - Chunk.Size]);
                if (ceiling && HasStalactite(worldX0 + x, y, worldZ0 + z))
                {
                    blocks[i] = StalactiteFor(blocks[i + Chunk.Size]);
                    StampDrip(blocks, x, y, z, worldY0);
                    continue;
                }
                if (floor && HasStalagmite(worldX0 + x, y, worldZ0 + z))
                    blocks[i] = StalagmiteFor(blocks[i - Chunk.Size]);
            }
        }
    }

    /// <summary>
    /// Every world y <see cref="Stamp"/> can write in a chunk over <paramref name="column"/>: a
    /// formation goes at a y at or below its column's <c>top</c>, at most
    /// <c>height - CaveFormationMinDepth &lt;= MaxHeight - CaveFormationMinDepth</c>, and a drip
    /// only below its stalactite. No lower bound: a cave may lie at any depth.
    /// </summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(int.MinValue, column.MaxHeight - WorldFeatureConfig.CaveFormationMinDepth);

    // Its drip point: the first free cell over the column's floor below it
    private static void StampDrip(ushort[] blocks, int x, int y, int z, int worldY0)
    {
        for (var drip = y - 1; drip > worldY0; drip--)
        {
            var dl = drip - worldY0;
            if (dl <= 0) break;
            var di = Chunk.Idx(x, dl, z);
            if (blocks[di] != BlockType.Air) break;
            if (blocks[di - Chunk.Size] == BlockType.Air) continue;
            if (BlockType.IsSolid(blocks[di - Chunk.Size])) blocks[di] = StalagmiteFor(blocks[di - Chunk.Size]);
            break;
        }
    }
}
