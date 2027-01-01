using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Structures;

/// <summary>
/// The paper nests of the insects' home (<see cref="InsectHome"/>): some chunks hang one of the
/// <see cref="StructureKind.Nest"/> templates under a ceiling, a branch or a crown, turned any way. Every decision is a
/// hash of the chunk and the seed read against the chunk's own cells, and a nest never leaves its chunk, so no two
/// chunks have to agree on one.
/// </summary>
internal static class WaspNestPlacement
{
    private const int Salt = 0x3A59;

    /// <summary>Hangs the nest of the chunk at world origin (worldX0, worldY0, worldZ0), when it has one and room for
    /// it.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        var hash = SplitMix64.Mix(SplitMix64.Hash(worldX0, worldZ0, WorldSeed.Value ^ Salt) + (ulong)(uint)worldY0);
        if (SplitMix64.Unit(hash, 0) >= WaspConfig.NestChunkChance) return;
        if (!StructureRegistry.TryPick(StructureKind.Nest, null, SplitMix64.Unit(hash, 1), out var nest)) return;

        var turns = (int)(SplitMix64.Unit(hash, 2) * 4f) & 3;
        for (var attempt = 0; attempt < WaspConfig.NestColumnTries; attempt++)
        {
            // One free cell all round, so its wasps get out
            var span = Chunk.Size - nest.Size - 1;
            var x = 1 + (int)(SplitMix64.Unit(hash, 3 + attempt * 2) * span);
            var z = 1 + (int)(SplitMix64.Unit(hash, 4 + attempt * 2) * span);
            if (CeilingOver(blocks, nest, turns, x, z) is not { } ceiling) continue;
            var bottom = ceiling - nest.Height;
            if (!InsectHome.Contains(worldX0 + x, worldY0 + bottom, worldZ0 + z)) continue;
            StructureStamper.Stamp(blocks, ref state, worldX0, worldY0, worldZ0, nest, turns, worldX0 + x, worldY0 + bottom,
                worldZ0 + z, int.MinValue, int.MaxValue);
            return;
        }
    }

    // The highest local y whose cells hold the nest up over enough free air, or null
    private static int? CeilingOver(ushort[] blocks, StructureTemplate nest, int turns, int x, int z)
    {
        for (var y = Chunk.SizeMask; y >= nest.Height + WaspConfig.NestAirBelowBlocks; y--)
            if (Holds(blocks, nest, turns, x, y, z) && IsOpenBelow(blocks, nest, x, y, z)) return y;
        return null;
    }

    private static bool Holds(ushort[] blocks, StructureTemplate nest, int turns, int x, int y, int z)
    {
        for (var dz = 0; dz < nest.Size; dz++)
        for (var dx = 0; dx < nest.Size; dx++)
            if (nest.CellAt(turns, dx, nest.Height - 1, dz) > 0 && !BlockType.IsSolid(blocks[Chunk.Idx(x + dx, y, z + dz)]))
                return false;
        return true;
    }

    private static bool IsOpenBelow(ushort[] blocks, StructureTemplate nest, int x, int y, int z)
    {
        for (var dy = 1; dy <= nest.Height + WaspConfig.NestAirBelowBlocks; dy++)
        for (var dz = -1; dz <= nest.Size; dz++)
        for (var dx = -1; dx <= nest.Size; dx++)
            if (blocks[Chunk.Idx(x + dx, y - dy, z + dz)] != BlockType.Air) return false;
        return true;
    }
}
