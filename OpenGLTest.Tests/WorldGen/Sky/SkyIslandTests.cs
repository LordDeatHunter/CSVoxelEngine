using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>The sky islands and the cloud sea (L-12).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyIslandTests
{
    private const int Volume = Chunk.Size * Chunk.Size * Chunk.Size;

    public SkyIslandTests() => TestContent.EnsureLoaded();

    /// <summary>The first islands a ring scan of island cells finds around the origin.</summary>
    private static List<SkyIsland> IslandsNearOrigin(int count)
    {
        var found = new List<SkyIsland>();
        for (var ring = 0; ring < 200 && found.Count < count; ring++)
        for (var gx = -ring; gx <= ring; gx++)
        for (var gz = -ring; gz <= ring; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
            if (LegacySkyIslands.TryGetIsland(gx, gz, out var island)) found.Add(island);
        }

        Assert.NotEmpty(found);
        return found;
    }

    private static SkyIsland BiggestNearOrigin()
    {
        var best = default(SkyIsland);
        foreach (var island in IslandsNearOrigin(12))
            if (island.Radius > best.Radius) best = island;
        return best;
    }

    private static Chunk Generate(int cx, int cy, int cz)
    {
        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk;
    }

    /// <summary>What the sky holds at a cell far above every column's ground: a sky tree's cell, island (with
    /// its flora), cloud sea, cloud patch or air, from the tree shapes and the three point queries.</summary>
    private static ushort ExpectedSky(int x, int y, int z)
    {
        var tree = SkyTreeCell(x, y, z);
        var island = SkyIslandGenerator.BlockAt(x, y, z);
        // A tree grows over the flora, never into the island
        if (tree != BlockType.Air && !BlockType.IsSolid(island)) return tree;
        if (island != BlockType.Air) return island;
        if (CloudSeaGenerator.IsCloud(x, y, z) || CloudPatchGenerator.IsCloud(x, y, z)) return CloudPatchGenerator.CloudBlock;
        return BlockType.Air;
    }

    /// <summary>The block of the sky tree rooted in the cell's tree cell at (x, y, z), or air.</summary>
    private static ushort SkyTreeCell(int x, int y, int z)
    {
        foreach (var tree in SkyTrees.TreesOf(SkyTrees.CellOf(x), SkyTrees.CellOf(z)))
        foreach (var cell in tree.Cells)
            if (cell.X == x && cell.Y == y && cell.Z == z)
                return cell.Block;
        return BlockType.Air;
    }

    [Fact]
    public void CollectIslandsNeverOverflowsTheSharedBuffer()
    {
        // A chunk box and the sky ruin's grown box, over the origin's sky and a continent's
        var ruinMargin = StructureRegistry.MaxSize / 2 + 1;
        var origins = new List<(int X, int Z)> { (0, 0) };
        var nearest = float.MaxValue;
        var landmassCenter = (X: 0, Z: 0);
        for (var gx = -3; gx <= 3; gx++)
        for (var gz = -3; gz <= 3; gz++)
        {
            if (!SkyLandmasses.TryGetLandmass(gx, gz, out var landmass)) continue;
            var d = landmass.CenterX * landmass.CenterX + landmass.CenterZ * landmass.CenterZ;
            if (d >= nearest) continue;
            nearest = d;
            landmassCenter = ((int)landmass.CenterX, (int)landmass.CenterZ);
        }
        Assert.True(nearest < float.MaxValue, "no landmass near the origin");
        origins.Add(landmassCenter);

        Span<SkyIsland> into = new SkyIsland[4 * SkyIslands.MaxIslandsPerBox];
        var most = 0;
        foreach (var (ox, oz) in origins)
        for (var x0 = ox - 1024; x0 < ox + 1024; x0 += 2 * Chunk.Size)
        for (var z0 = oz - 1024; z0 < oz + 1024; z0 += 2 * Chunk.Size)
        {
            var chunk = SkyIslands.CollectIslands(x0, z0, x0 + Chunk.Size - 1, z0 + Chunk.Size - 1, into);
            var ruin = SkyIslands.CollectIslands(x0 - ruinMargin, z0 - ruinMargin, x0 + Chunk.Size - 1 + ruinMargin,
                z0 + Chunk.Size - 1 + ruinMargin, into);
            most = Math.Max(most, Math.Max(chunk, ruin));
        }

        Assert.True(most <= SkyIslands.MaxIslandsPerBox, $"{most} islands reach one box");
        Assert.True(most > 0);
    }

    [Fact]
    public void GeneratedSkyChunksEqualThePointQueryAcrossSeams()
    {
        var island = BiggestNearOrigin();
        var cx = (int)MathF.Floor(island.CenterX) >> Chunk.SizeShift;
        var cz = (int)MathF.Floor(island.CenterZ) >> Chunk.SizeShift;
        var islandBlocks = 0;
        var seaBlocks = 0;
        var layers = new List<int> { SkyIslandConfig.CloudSeaBottomY >> Chunk.SizeShift };
        for (var cy = (island.BaseY - (int)island.Depth - 14) >> Chunk.SizeShift;
             cy <= (island.BaseY + SkyIslandConfig.IslandFloraHeadroom + 8) >> Chunk.SizeShift; cy++)
            layers.Add(cy);

        for (var dcx = -1; dcx <= 0; dcx++)
        for (var dcz = -1; dcz <= 0; dcz++)
        foreach (var cy in layers)
        {
            var chunk = Generate(cx + dcx, cy, cz + dcz);
            Assert.True(chunk.IsBlockDataReady);
            var solid = 0;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var wx = (cx + dcx) * Chunk.Size + x;
                var wy = cy * Chunk.Size + y;
                var wz = (cz + dcz) * Chunk.Size + z;
                var block = chunk.GetLocalBlock(x, y, z);
                // A ruin on the island owns its footprint cells; the point query knows nothing of it
                if (!RuinPlacement.SkyRuinOwns(wx, wy, wz)) Assert.Equal(ExpectedSky(wx, wy, wz), block);
                if (block == BlockType.Air) continue;
                solid++;
                if (block == CloudPatchGenerator.CloudBlock) seaBlocks++;
                else islandBlocks++;
            }

            // A chunk holding island or sea counts it, so it meshes like any other non-empty chunk
            Assert.Equal(solid, chunk.SolidCount);
        }

        Assert.True(islandBlocks > 0 && seaBlocks > 0, $"{islandBlocks} island and {seaBlocks} sea cells");
    }

    [Fact]
    public void TheSkyFollowsTheWorldSeed()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            var first = SkyCells();
            WorldSeed.Apply(WorldSeed.Default + 7);
            Assert.False(first.SetEquals(SkyCells()));
            WorldSeed.Apply(WorldSeed.Default);
            Assert.True(first.SetEquals(SkyCells()));
            Assert.NotEmpty(first);
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void ARepeatedBoxAnswersForTheCurrentSeedOnly()
    {
        // CollectIslands remembers a thread's recent boxes: asking one again must give what a fresh walk gives, and a
        // reseed must never be answered from the previous seed's islands
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            var box = FirstBoxHoldingIslands();
            var first = Collect(box);
            Assert.Equal(first, Collect(box));

            WorldSeed.Apply(WorldSeed.Default + 7);
            var reseeded = Collect(box);
            Assert.NotEqual(first, reseeded);
            Assert.Equal(reseeded, Collect(box));

            WorldSeed.Apply(WorldSeed.Default);
            Assert.Equal(first, Collect(box));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void AnIslandStampDoesNotDependOnWhatTheThreadStampedBefore()
    {
        // The stamp keeps a thread's island column shapes from one chunk of a column to the next (SkyColumnShapes): the
        // band must come out the same in any order, after another column, and after a reseed and back
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
            var (x0, z0) = FirstBoxHoldingIslands();
            var fresh = BandStamps(x0, z0, ascending: true, otherColumnBetween: true);
            Assert.Contains(fresh, b => b != BlockType.Air);
            Assert.Equal(fresh, BandStamps(x0, z0, ascending: true, otherColumnBetween: false));
            Assert.Equal(fresh, BandStamps(x0, z0, ascending: false, otherColumnBetween: false));

            WorldSeed.Apply(WorldSeed.Default + 7);
            var reseeded = BandStamps(x0, z0, ascending: true, otherColumnBetween: true);
            Assert.Equal(reseeded, BandStamps(x0, z0, ascending: true, otherColumnBetween: false));

            WorldSeed.Apply(WorldSeed.Default);
            Assert.Equal(fresh, BandStamps(x0, z0, ascending: true, otherColumnBetween: false));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    // The island stamps of every chunk of column (x0, z0)'s island band, in band order whatever the stamping order
    private static ushort[] BandStamps(int x0, int z0, bool ascending, bool otherColumnBetween)
    {
        var lo = WorldGenerationConfig.SkyIslandBottomY >> Chunk.SizeShift;
        var hi = WorldGenerationConfig.SkyIslandTopY >> Chunk.SizeShift;
        var band = new ushort[(hi - lo + 1) * Volume];
        var scratch = new ushort[Volume];
        for (var i = 0; i <= hi - lo; i++)
        {
            var cy = ascending ? lo + i : hi - i;
            if (otherColumnBetween) SkyIslandGenerator.Stamp(new ushort[Volume], x0 + 4096, cy * Chunk.Size, z0);
            Array.Clear(scratch);
            SkyIslandGenerator.Stamp(scratch, x0, cy * Chunk.Size, z0);
            scratch.CopyTo(band, (cy - lo) * Volume);
        }

        return band;
    }

    private static (int X, int Z) FirstBoxHoldingIslands()
    {
        for (var x = 0; x < 4096; x += Chunk.Size)
            if (Collect((x, 0)).Length > 0) return (x, 0);
        throw new InvalidOperationException("no sky island reaches the first 4096 blocks of the x axis");
    }

    private static SkyIsland[] Collect((int X, int Z) box)
    {
        Span<SkyIsland> islands = new SkyIsland[SkyIslands.MaxIslandsPerBox];
        var count = SkyIslands.CollectIslands(box.X, box.Z, box.X + Chunk.Size - 1, box.Z + Chunk.Size - 1, islands);
        return islands[..count].ToArray();
    }

    /// <summary>The island centers and the cloud sea columns over a fixed patch of the sky.</summary>
    private static HashSet<(int, int, int)> SkyCells()
    {
        var set = new HashSet<(int, int, int)>();
        for (var gx = -20; gx <= 20; gx++)
        for (var gz = -20; gz <= 20; gz++)
            if (LegacySkyIslands.TryGetIsland(gx, gz, out var island))
                set.Add(((int)island.CenterX, island.BaseY, (int)island.CenterZ));
        for (var x = 0; x < 256; x += 8)
        for (var z = 0; z < 256; z += 8)
            if (CloudSeaGenerator.TryGetColumn(x, z, out var bottom, out var top))
                set.Add((x, bottom - top, z));
        return set;
    }
}
