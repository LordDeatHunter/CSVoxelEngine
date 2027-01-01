using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Structures.Citadels;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The chunky cloud batches between the sky islands (Dynamic only): bounded <see cref="PuffCloud"/>s of the
/// same <c>cloud_block</c> as the cloud sea (<see cref="CloudPatchGenerator.CloudBlock"/>), with clear sky between
/// them. The sky from <see cref="SkyIslandConfig.CloudBatchBottomY"/> up is cut into square cells and slots; each
/// cell's slot rolls at most one batch, which stays inside its cell and slot, so a cell asks only its own batch.
/// A slot first may wrap one of its small islands in a collar (<see cref="SkyIslandConfig.CloudNestChance"/>): a cloud
/// round its lower half that stops under the island's lowest top, never round a landmass, a lake, a ruin, a waystone
/// or a citadel. Otherwise it may hold a free batch (<see cref="SkyIslandConfig.CloudBatchChance"/>): a lobed cloud, or a worm
/// (<see cref="SkyIslandConfig.CloudWormShare"/>). Either keeps
/// <see cref="SkyIslandConfig.CloudBatchGap"/> from every other island's reach (its trees and structures included)
/// and from every citadel, and writes only air. A pure function of the cell, the slot and the seed, cached
/// (<see cref="GenerationalCache{TKey, TValue}"/>); <see cref="IsCloud"/> is what <see cref="Stamp"/> writes into air.
/// </summary>
public static class SkyCloudBatches
{
    /// <summary>"SKYC": a slot's rolls hash with this plus the slot.</summary>
    private const int Salt = 0x534B5943;

    private const int Cell = SkyIslandConfig.CloudBatchCellBlocks;
    private const int SlotHeight = SkyIslandConfig.CloudBatchSlotHeight;
    private const int Bottom = SkyIslandConfig.CloudBatchBottomY;
    private const int Gap = SkyIslandConfig.CloudBatchGap;

    /// <summary>How many slots fit between the bottom and the top of the islands.</summary>
    internal static readonly int Slots = (WorldGenerationConfig.SkyIslandTopY - Bottom + 1) / SlotHeight;

    private static readonly GenerationalCache<(int X, int Z, int Slot), PuffCloud?> Cache =
        new(SkyIslandConfig.CloudBatchCacheCapacity, SkyIslandConfig.CloudBatchCacheGenerations);

    private static readonly Func<(int X, int Z, int Slot), PuffCloud?> BuildFor = static key => Build(key.X, key.Z, key.Slot);

    /// <summary>Whether this world builds the batches: only a Dynamic world, whose sky has its upper storeys.</summary>
    internal static bool Live => SkyIslandConfig.CloudBatchesEnabled && SkyStoreys.Live > 1;

    /// <summary>Drops every cached batch (<see cref="WorldSeed.Apply"/>): they depend on the seed and the profile.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>Every world y <see cref="Stamp"/> can write.</summary>
    internal static StampBand WriteBand() => new(Bottom, Bottom + Slots * SlotHeight - 1);

    /// <summary>The batch of cell (cellX, cellZ) in <paramref name="slot"/>, or null.</summary>
    internal static PuffCloud? BatchAt(int cellX, int cellZ, int slot) =>
        Live && slot >= 0 && slot < Slots ? Cache.GetOrAdd((cellX, cellZ, slot), BuildFor) : null;

    /// <summary>The cell holding world column <paramref name="x"/> (or z).</summary>
    internal static int CellOf(int x) => (int)MathF.Floor(x / (float)Cell);

    /// <summary>The slot holding world y, or -1 under the first.</summary>
    internal static int SlotOf(int y) => y < Bottom ? -1 : (y - Bottom) / SlotHeight;

    /// <summary>Whether the cell belongs to a batch; on air this is what <see cref="Stamp"/> writes.</summary>
    public static bool IsCloud(int x, int y, int z) =>
        BatchAt(CellOf(x), CellOf(z), SlotOf(y)) is { } batch && batch.Contains(x, y, z);

    /// <summary>Writes the batches into the air cells of the chunk whose minimum corner is (worldX0, worldY0, worldZ0).</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        if (!Live) return;
        var maxX = worldX0 + Chunk.Size - 1;
        var maxY = worldY0 + Chunk.Size - 1;
        var maxZ = worldZ0 + Chunk.Size - 1;
        for (var cx = CellOf(worldX0); cx <= CellOf(maxX); cx++)
        for (var cz = CellOf(worldZ0); cz <= CellOf(maxZ); cz++)
        for (var slot = Math.Max(0, SlotOf(worldY0)); slot <= Math.Min(Slots - 1, SlotOf(maxY)); slot++)
        {
            if (BatchAt(cx, cz, slot) is not { } batch) continue;
            var (bx0, by0, bz0, bx1, by1, bz1) = batch.Bounds;
            for (var x = Math.Max(bx0, worldX0); x <= Math.Min(bx1, maxX); x++)
            for (var z = Math.Max(bz0, worldZ0); z <= Math.Min(bz1, maxZ); z++)
            for (var y = Math.Max(by0, worldY0); y <= Math.Min(by1, maxY); y++)
            {
                var i = Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0);
                if (blocks[i] == BlockType.Air && batch.Contains(x, y, z)) blocks[i] = CloudPatchGenerator.CloudBlock;
            }
        }
    }

    private static PuffCloud? Build(int cellX, int cellZ, int slot)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ (Salt + slot));
        var slotBottom = Bottom + slot * SlotHeight;
        if (SplitMix64.Unit(hash, 0) < SkyIslandConfig.CloudNestChance && TryNest(cellX, cellZ, slotBottom, hash) is { } collar)
            return collar;
        if (SplitMix64.Unit(hash, 1) >= SkyIslandConfig.CloudBatchChance) return null;

        // Grown once, then tried whole at each place, so its shape never depends on where it found room
        var cloud = SplitMix64.Unit(hash, 2) < SkyIslandConfig.CloudWormShare ? GrowWorm(hash) : GrowLobed(hash);
        var (minX, minY, minZ, maxX, maxY, maxZ) = cloud.Bounds;
        for (var i = 0; i < SkyIslandConfig.CloudBatchTries; i++)
        {
            var placed = cloud.Moved(cellX * Cell - minX + Roll(hash, 60 + 3 * i, Cell - (maxX - minX)),
                slotBottom - minY + Roll(hash, 61 + 3 * i, SlotHeight - (maxY - minY)),
                cellZ * Cell - minZ + Roll(hash, 62 + 3 * i, Cell - (maxZ - minZ)));
            if (IsClear(placed, null)) return placed;
        }

        return null;
    }

    private static int Roll(ulong hash, int index, int count) => (int)(SplitMix64.Unit(hash, index) * count);

    private static PuffCloud GrowLobed(ulong hash)
    {
        var radius = MathUtils.Lerp(SkyIslandConfig.CloudBatchMinRadius, SkyIslandConfig.CloudBatchMaxRadius,
            MathF.Pow(SplitMix64.Unit(hash, 3), SkyIslandConfig.CloudBatchSizeSkew));
        return LobedCumulus.Grow(CloudForm.Lobed, 0f, 0f, 0f, radius, 0.55f + 0.1f * SplitMix64.Unit(hash, 6),
            SkyIslandConfig.CloudLobeFlatness, int.MaxValue, hash);
    }

    private static PuffCloud GrowWorm(ulong hash) =>
        CloudWorm.Grow(MathUtils.Lerp(SkyIslandConfig.CloudWormMinLength, SkyIslandConfig.CloudWormMaxLength, SplitMix64.Unit(hash, 3)),
            SkyIslandConfig.CloudWormMinThickness, SkyIslandConfig.CloudWormMaxThickness, hash);

    // A collar round the first small island of the cell's slot that takes one, or null
    private static PuffCloud? TryNest(int cellX, int cellZ, int slotBottom, ulong hash)
    {
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(cellX * Cell, cellZ * Cell, cellX * Cell + Cell - 1, cellZ * Cell + Cell - 1, islands,
            slotBottom, slotBottom + SlotHeight - 1);
        foreach (var island in islands)
        {
            if (island.IsLandmass || island.Plan is not { } plan || plan.Size > SkyIslandConfig.CloudNestMaxIslandRadius || island.HasLake)
                continue;
            var radius = plan.Size + SkyIslandConfig.CloudNestMinMargin
                + (SkyIslandConfig.CloudNestMaxMargin - SkyIslandConfig.CloudNestMinMargin) * SplitMix64.Unit(hash, 2);
            // Bounds and all inside the cell
            if (island.CenterX - radius - 2f < cellX * Cell || island.CenterX + radius + 2f >= cellX * Cell + Cell
                || island.CenterZ - radius - 2f < cellZ * Cell || island.CenterZ + radius + 2f >= cellZ * Cell + Cell)
                continue;
            if (!TryLowestTop(plan.Body, out var lowestTop)) continue;

            // Cut flat under all of the island's land, widest a little under that, and round enough of its hull to hold it
            var capY = lowestTop - 1 - SkyIslandConfig.CloudNestTopClearance;
            var waistY = MathF.Min(island.BaseY - 0.5f * (island.BaseY - plan.Body.LowY), capY - 1f);
            if (capY < plan.Body.LowY + 2 || capY >= slotBottom + SlotHeight) continue;
            var collar = LobedCumulus.Grow(CloudForm.Collar, island.CenterX, waistY, island.CenterZ, radius, SkyIslandConfig.CloudNestMainShare,
                SkyIslandConfig.CloudNestFlatness, capY, hash);
            if (collar.Bounds.MinY < slotBottom) continue;
            if (RuinPlacement.TryFindSkySite(island, out _, out _, out _, out _, out _)
                || WaystonePlacement.TryFindSky(island, out _, out _))
                continue;
            if (IsClear(collar, island)) return collar;
        }
        return null;
    }

    // The lowest top of the island's columns: a collar under it buries none of the island's surface
    private static bool TryLowestTop(SkyIslandBody body, out int lowest)
    {
        lowest = int.MaxValue;
        for (var x = body.MinX; x <= body.MaxX; x++)
        for (var z = body.MinZ; z <= body.MaxZ; z++)
            foreach (ref readonly var span in body.At(x, z)) lowest = Math.Min(lowest, span.Top);
        return lowest != int.MaxValue;
    }

    // Whether the cloud keeps the gap from every island but its own (their reach, plants, trees and structures over
    // them) and from every citadel
    private static bool IsClear(PuffCloud cloud, SkyIsland? own)
    {
        var (minX, minY, minZ, maxX, maxY, maxZ) = cloud.Bounds;
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(minX - Gap, minZ - Gap, maxX + Gap, maxZ + Gap, islands,
            minY - Gap - StructureRegistry.MaxSize, maxY + Gap + SlotHeight);
        foreach (var island in islands)
        {
            if (own is { } nested && island == nested) continue;
            if (island.Plan is { } plan)
            {
                if (!IsClear(cloud, island, plan.Body)) return false;
                continue;
            }

            SkyIslands.Reach(island, out var low, out var high);
            if (high + StructureRegistry.MaxSize + Gap >= minY && low - Gap <= maxY) return false;
        }
        return !SkyCitadels.Meets(minX - Gap, minY - Gap, minZ - Gap, maxX + Gap, maxY + Gap, maxZ + Gap)
               && !SkyHomes.Meets(minX - Gap, minY - Gap, minZ - Gap, maxX + Gap, maxY + Gap, maxZ + Gap);
    }

    // Whether the cloud keeps the gap from an organic island: from its land and the trees over it puff by puff and column by
    // column, since such an island is close to its neighbors and leaves room beside and under it, and its box from the ruin
    private static bool IsClear(PuffCloud cloud, in SkyIsland island, SkyIslandBody body)
    {
        var (minX, minY, minZ, maxX, maxY, maxZ) = cloud.Bounds;
        for (var x = Math.Max(minX - Gap, body.MinX); x <= Math.Min(maxX + Gap, body.MaxX); x++)
        for (var z = Math.Max(minZ - Gap, body.MinZ); z <= Math.Min(maxZ + Gap, body.MaxZ); z++)
            foreach (ref readonly var span in body.At(x, z))
                if (cloud.IsNear(x, z, span.Bottom, span.Water + SkyIslandConfig.IslandFloraHeadroom, Gap)) return false;

        // A fall may drop through a cloud; the trees of a grove may not stand in one, nor a platform hang in it
        if ((body.Feature is SkyIslandFeature.Grove || SkyIslandFeatures.HangsDecks(body.Feature))
            && SkyGrowths.Of(island).Meets(minX - Gap, minY - Gap, minZ - Gap, maxX + Gap, maxY + Gap, maxZ + Gap)) return false;

        return !RuinPlacement.TryFindSkySite(island, out _, out _, out var ruinX, out var ruinZ, out var top)
               || top - Gap > maxY || top + StructureRegistry.MaxSize + Gap < minY
               || Math.Abs(ruinX - (minX + maxX) / 2) > (maxX - minX) / 2 + StructureRegistry.MaxSize + Gap
               || Math.Abs(ruinZ - (minZ + maxZ) / 2) > (maxZ - minZ) / 2 + StructureRegistry.MaxSize + Gap;
    }
}
