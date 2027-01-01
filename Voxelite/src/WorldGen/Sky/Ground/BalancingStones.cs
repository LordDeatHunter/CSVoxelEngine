using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Citadels;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// The stones of the biome of balancing stones (<see cref="SkyBiome.BalancingStones"/>): the sky is cut into square cells of
/// <see cref="SkyGroundConfig.StoneCellBlocks"/> columns, and a cell of every storey holds at most one, on nearly level
/// gravel, clear of the island's ruin, waystone and citadel (<see cref="StoneCarver"/> shapes it). Like a sky tree it is
/// built whole, cached, and stamped part by part by every chunk it crosses, so it is the same whichever chunk asks. The
/// gravel reads the stones to rake its rings (<see cref="SkyGravel"/>), and they read the bare land alone, never its dress.
/// A pure function of (cell, storey, seed). Dynamic worlds only.
/// </summary>
internal static class BalancingStones
{
    private const int CellBlocks = SkyGroundConfig.StoneCellBlocks;
    private const int Reach = SkyGroundConfig.StoneReach;
    private const int Salt = 0x534B4253; // "SKBS"

    // The ground a stone needs: this far round its middle
    private const int FootBlocks = 3;

    private static readonly GenerationalCache<(int X, int Z, int Storey), BalancingStone?> Cache =
        new(SkyGroundConfig.StoneCacheCapacity, SkyGroundConfig.StoneCacheGenerations);

    private static readonly Func<(int X, int Z, int Storey), BalancingStone?> BuildFor =
        static key => Build(key.X, key.Z, key.Storey);

    /// <summary>Drops every cached stone (<see cref="WorldSeed.Apply"/>).</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>Which stone cell world column coordinate <paramref name="v"/> lies in.</summary>
    internal static int CellOf(int v) => (int)Math.Floor((double)v / CellBlocks);

    /// <summary>The stone of <paramref name="storey"/> in cell (cellX, cellZ), or null.</summary>
    internal static BalancingStone? StoneOf(int cellX, int cellZ, int storey) => Cache.GetOrAdd((cellX, cellZ, storey), BuildFor);

    /// <summary>The stone whose middle lies nearest to column (x, z) on the same ground as <paramref name="top"/>, of those
    /// whose rings can reach it, or null.</summary>
    internal static BalancingStone? NearestTo(int x, int z, int top, out float distance)
    {
        // A foot reaches at most the stone's own reach
        const int ring = Reach + (int)SkyGroundConfig.RingBlocks + 1;
        const int step = 6;
        distance = float.MaxValue;
        BalancingStone? nearest = null;
        int low = SkyStoreys.OfHeight(top - step), high = SkyStoreys.OfHeight(top + step);
        for (var storey = low; storey <= high; storey++)
        for (var cx = CellOf(x - ring); cx <= CellOf(x + ring); cx++)
        for (var cz = CellOf(z - ring); cz <= CellOf(z + ring); cz++)
        {
            if (StoneOf(cx, cz, storey) is not { } stone || Math.Abs(stone.Ground - top) > step) continue;
            float dx = x - stone.X, dz = z - stone.Z;
            var d = MathF.Sqrt(dx * dx + dz * dz);
            if (d >= distance) continue;
            (nearest, distance) = (stone, d);
        }

        return nearest;
    }

    /// <summary>Adds the cells of every stone of <paramref name="storey"/> reaching into the square of columns at (x0, z0) to
    /// <paramref name="into"/>: what a tree there must grow round.</summary>
    internal static void CollectCells(int x0, int z0, int size, int storey, HashSet<long> into)
    {
        for (var cx = CellOf(x0 - Reach); cx <= CellOf(x0 + size - 1 + Reach); cx++)
        for (var cz = CellOf(z0 - Reach); cz <= CellOf(z0 + size - 1 + Reach); cz++)
            if (StoneOf(cx, cz, storey) is { } stone)
                foreach (var cell in stone.Cells) into.Add(CellKey.Pack(cell.X, cell.Y, cell.Z));
    }

    /// <summary>Writes the part of every stone inside the chunk whose minimum corner is (worldX0, worldY0, worldZ0) over air
    /// and plants. Runs after <see cref="SkyIslandGenerator.Stamp"/>.</summary>
    internal static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        if (!SkyBiomes.OnSkyGround || !WriteBand().Reaches(worldY0)) return;
        const int last = Chunk.Size - 1;
        var buffer = new SkyIslandBuffer();
        if (SkyIslands.CollectIslands(worldX0, worldZ0, worldX0 + last, worldZ0 + last, buffer,
                worldY0 - SkyGroundConfig.StoneMaxHeight, worldY0 + last) == 0)
            return;

        int low = SkyStoreys.OfHeight(worldY0 - SkyGroundConfig.StoneMaxHeight), high = SkyStoreys.OfHeight(worldY0 + last + 1);
        for (var storey = low; storey <= high; storey++)
        for (var cx = CellOf(worldX0 - Reach); cx <= CellOf(worldX0 + last + Reach); cx++)
        for (var cz = CellOf(worldZ0 - Reach); cz <= CellOf(worldZ0 + last + Reach); cz++)
        {
            if (StoneOf(cx, cz, storey) is not { } stone || stone.MaxY < worldY0 || stone.MinY > worldY0 + last) continue;
            foreach (var (x, y, z, block) in stone.Cells)
            {
                int lx = x - worldX0, ly = y - worldY0, lz = z - worldZ0;
                if ((uint)lx > last || (uint)ly > last || (uint)lz > last) continue;
                var index = Chunk.Idx(lx, ly, lz);
                if (!BlockType.IsSolid(blocks[index])) blocks[index] = block;
            }
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: the island band.</summary>
    internal static StampBand WriteBand() => SkyIslandGenerator.WriteBand();

    private static BalancingStone? Build(int cellX, int cellZ, int storey)
    {
        const int margin = SkyGroundConfig.StoneCellMargin;
        const int room = CellBlocks - 2 * margin;
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ (Salt + 0x100 * storey));
        if (SplitMix64.Unit(hash, 0) >= SkyGroundConfig.StoneChance) return null;
        var x = cellX * CellBlocks + margin + (int)(SplitMix64.Unit(hash, 1) * room);
        var z = cellZ * CellBlocks + margin + (int)(SplitMix64.Unit(hash, 2) * room);
        // The biome's own noise first: it holds a small share of the sky, and asking it is cheap
        if (!SkyBiomeField.StonesNear(x, z)) return null;
        if (!SkyTrees.TryPickRootIsland(x, z, storey, SplitMix64.Unit(hash, 3), out var island, out var top)
            || SkyBiomes.OfColumn(island, x, z) != SkyBiome.BalancingStones || !IsLevel(island, x, z, top)
            || MeetsStructure(island, x, z, top))
            return null;

        var space = new SkyTreeSpace(x - Reach, z - Reach, 2 * Reach + 1, top - SkyGroundConfig.StoneMaxSlope,
            top + SkyGroundConfig.StoneMaxHeight);
        var carver = new StoneCarver(x, top, z, SplitMix64.Mix(hash + 5), space.IsFree);
        var foot = carver.Carve(SplitMix64.Unit(hash, 4));
        var cells = carver.Cells();
        return cells.Length == 0 ? null : new BalancingStone(x, top, z, foot, cells).Measured();
    }

    private static bool IsLevel(in SkyIsland island, int x, int z, int top)
    {
        for (var dx = -FootBlocks; dx <= FootBlocks; dx++)
        for (var dz = -FootBlocks; dz <= FootBlocks; dz++)
            if (Math.Abs(SkySlope.StepTo(island, x + dx, z + dz, top)) > SkyGroundConfig.StoneMaxSlope) return false;
        return true;
    }

    // Whether the island's ruin, its waystone or a citadel stands where the stone would
    private static bool MeetsStructure(in SkyIsland island, int x, int z, int top)
    {
        if (RuinPlacement.SkyRuinRolls(island, RuinPlacement.SkyHash(island)))
        {
            if (RuinPlacement.TryFindSkySite(island, out var template, out _, out var rx, out var rz, out _)
                && IsNear(rx, rz, template.Half)) return true;
            if (WaystonePlacement.TryFindSky(island, out _, out var waystone) && IsNear(waystone.X, waystone.Z, waystone.Template.Half))
                return true;
        }

        return WorldFeatureConfig.CitadelsEnabled && SkyCitadels.Meets(x - Reach, top, z - Reach, x + Reach, top + SkyGroundConfig.StoneMaxHeight, z + Reach);

        bool IsNear(int sx, int sz, int half) => Math.Max(Math.Abs(x - sx), Math.Abs(z - sz)) <= half + Reach + 1;
    }
}
