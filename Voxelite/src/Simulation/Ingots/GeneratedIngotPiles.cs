using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation.Ingots;

/// <summary>
/// Fills the ingot piles the world generated (a forge hall's stores). Generation writes only a block, so such a pile is an
/// ingot's own model block (<see cref="Item.IngotBlockId"/>) with the pile renderer; every
/// <see cref="IngotPileConfig.GeneratedScanSeconds"/> each one near a player that holds nothing yet gets a few of its ingots
/// in the <see cref="IngotPileManager"/>, as many as its cell hashes to. From there it is a pile like any other: saved,
/// sent, added to and emptied, which clears its block, so it never fills again. Authoritative worlds only; main thread.
/// </summary>
internal sealed class GeneratedIngotPiles
{
    private readonly (ushort Block, ushort Ingot)[] _kinds = ItemRegistry.All
        .Where(item => item.UseAction == ItemUseAction.PlaceIngot
                       && BlockType.ById[item.IngotBlockId]?.Renderer == BlockRenderer.IngotPile)
        .Select(item => (item.IngotBlockId, item.Id)).ToArray();

    private float _scan;

    internal void Update(float deltaTime, ChunkManager chunks, IngotPileManager piles, IReadOnlyList<IMobTarget> players)
    {
        _scan -= deltaTime;
        if (_scan > 0f) return;
        _scan = IngotPileConfig.GeneratedScanSeconds;

        const int r = IngotPileConfig.GeneratedScanChunks;
        foreach (var player in players)
        {
            var home = VoxelCoords.ChunkPosOf(player.Eye);
            for (var dx = -r; dx <= r; dx++)
            for (var dy = -r; dy <= r; dy++)
            for (var dz = -r; dz <= r; dz++)
                if (chunks.Chunks.TryGetValue(home + new Vector3(dx, dy, dz), out var chunk) && chunk.IsBlockDataReady)
                    FillChunk(chunk, chunks, piles);
        }
    }

    private void FillChunk(Chunk chunk, ChunkManager chunks, IngotPileManager piles)
    {
        var storage = chunk.Storage;
        var origin = chunk.Position * Chunk.Size;
        foreach (var (block, ingot) in _kinds)
        {
            // A chunk without the block answers from its palette
            for (var i = storage.IndexOf(block, 0); i >= 0; i = storage.IndexOf(block, i + 1))
                Fill(chunks, piles, (int)origin.X + (i >> 8), (int)origin.Y + (i >> 4 & Chunk.SizeMask),
                    (int)origin.Z + (i & Chunk.SizeMask), ingot);
        }
    }

    private static void Fill(ChunkManager chunks, IngotPileManager piles, int x, int y, int z, ushort ingot)
    {
        if (piles.CountAt(x, y, z) > 0) return;
        const int spread = IngotPileConfig.GeneratedMax - IngotPileConfig.GeneratedMin + 1;
        var count = IngotPileConfig.GeneratedMin + (int)(SplitMix64.Unit(SplitMix64.Hash(x, z, y), 0) * spread);
        for (var i = 0; i < count; i++) piles.TryAdd(chunks, x, y, z, ingot);
    }
}
