using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Lod.Cells;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// The sky's storeys over its first band: every upper storey's island stays in its band and over the first band,
/// islands of neighboring storeys and the high landmasses hang clear of one another, the stamp equals the point query
/// across chunk seams up there too, an ordinary island of the first band sees several islands overhead at different
/// heights, the middle of the sky has islands above and below, the high landmasses grow rarer with height, the far
/// LOD's scanner reads every upper chunk an island writes, and a Legacy world builds the first band alone.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyStoreyTests
{
    public SkyStoreyTests() => TestContent.EnsureLoaded();

    private static readonly int[] Seeds = [WorldSeed.Default, WorldSeed.Default + 7, WorldSeed.Default + 7919];

    /// <summary>Every surviving island of <paramref name="storey"/> whose cell lies within <paramref name="cells"/> of the origin.</summary>
    private static List<SkyIsland> IslandsOf(int storey, int cells)
    {
        var found = new List<SkyIsland>();
        for (var gx = -cells; gx <= cells; gx++)
        for (var gz = -cells; gz <= cells; gz++)
        for (var layer = 0; layer < SkyStoreys.Layers(storey); layer++)
            if (SkyIslands.TryGetIsland(gx, gz, out var island, layer, storey))
                found.Add(island);
        return found;
    }

    private static List<SkyIsland> HighLandmasses(int cells)
    {
        var found = new List<SkyIsland>();
        for (var gx = -cells; gx <= cells; gx++)
        for (var gz = -cells; gz <= cells; gz++)
            if (SkyLandmasses.TryGetLandmass(gx, gz, out var landmass, SkyStoreys.HighLandmasses))
                found.Add(landmass);
        return found;
    }

    private static void ForEachSeed(Action body, int seeds = int.MaxValue)
    {
        try
        {
            foreach (var seed in Seeds.Take(seeds))
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                body();
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static Chunk Generate(int cx, int cy, int cz)
    {
        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk;
    }

    [Fact]
    public void EveryUpperIslandStaysInItsStoreysBandOverTheFirstBand()
    {
        ForEachSeed(() =>
        {
            for (var storey = 1; storey < SkyStoreys.Count; storey++)
            {
                var islands = IslandsOf(storey, 8);
                Assert.NotEmpty(islands);
                foreach (var island in islands)
                {
                    Assert.Equal(storey, island.Storey);
                    Assert.InRange(island.Floor, SkyStoreys.Bottom(storey), SkyStoreys.Top(storey));
                    Assert.InRange(island.Ceiling, SkyStoreys.Bottom(storey), SkyStoreys.Top(storey));
                    Assert.True(island.Floor > SkyIslandConfig.FirstStoreyTopY);
                }
            }

            // A high landmass's land, vines and flora headroom stay between the first band's top and the sky's top
            foreach (var landmass in HighLandmasses(3))
            for (var x = (int)(landmass.CenterX - landmass.Radius); x <= landmass.CenterX + landmass.Radius; x += 7)
            for (var z = (int)(landmass.CenterZ - landmass.Radius); z <= landmass.CenterZ + landmass.Radius; z += 7)
            {
                if (!SkyIslandGenerator.TryGetColumn(landmass, x, z, out var bottom, out var top)) continue;
                Assert.True(bottom - SkyIslandConfig.SkyVineMaxLength > SkyIslandConfig.FirstStoreyTopY, $"{landmass} at {x},{z}: {bottom}");
                Assert.True(top + SkyIslandConfig.IslandFloraHeadroom <= WorldGenerationConfig.SkyIslandTopY, $"{landmass} at {x},{z}: {top}");
                SkyIslands.Reach(landmass, out var low, out var high);
                Assert.InRange(bottom - SkyIslandConfig.SkyVineMaxLength, low, high);
                Assert.InRange(top + SkyIslandConfig.IslandFloraHeadroom, low, high);
            }
        });
    }

    [Fact]
    public void IslandsOfNeighboringStoreysHangClearOfOneAnother()
    {
        ForEachSeed(() =>
        {
            var upper = new List<SkyIsland>();
            for (var storey = 1; storey < SkyStoreys.Count; storey++) upper.AddRange(IslandsOf(storey, 6));

            var stacked = 0;
            for (var i = 0; i < upper.Count; i++)
            for (var j = i + 1; j < upper.Count; j++)
            {
                var a = upper[i];
                var b = upper[j];
                var dx = a.CenterX - b.CenterX;
                var dz = a.CenterZ - b.CenterZ;
                var spacing = a.Radius + b.Radius + SkyIslandConfig.IslandGapBlocks;
                if (dx * dx + dz * dz >= spacing * spacing) continue;
                // Close enough to crowd: their reaches in height, flora headroom and vines included, never meet
                Assert.True(a.Ceiling < b.Floor || b.Ceiling < a.Floor, $"{a} meets {b}");
                if (a.Storey != b.Storey) stacked++;
            }

            Assert.True(stacked > 0, "no island of one storey hangs over one of another");
        });
    }

    [Fact]
    public void UpperIslandsHangClearOverAndUnderTheHighLandmasses()
    {
        ForEachSeed(() =>
        {
            var landmasses = HighLandmasses(4);
            Assert.NotEmpty(landmasses);
            var overLand = 0;
            for (var storey = 1; storey < SkyStoreys.Count; storey++)
            foreach (var island in IslandsOf(storey, 14))
            foreach (var landmass in landmasses)
            {
                var r = (int)MathF.Ceiling(island.Radius);
                for (var x = (int)island.CenterX - r; x <= (int)island.CenterX + r; x += 2)
                for (var z = (int)island.CenterZ - r; z <= (int)island.CenterZ + r; z += 2)
                {
                    if (!SkyIslandGenerator.TryGetColumn(island, x, z, out var bottom, out var top)) continue;
                    if (!SkyIslandGenerator.TryGetColumn(landmass, x, z, out var landBottom, out var landTop)) continue;
                    overLand++;
                    Assert.True(bottom > landTop + SkyIslandConfig.IslandFloraHeadroom || top + SkyIslandConfig.IslandFloraHeadroom < landBottom,
                        $"{island} ({bottom}..{top}) meets {landmass} ({landBottom}..{landTop}) at ({x}, {z})");
                }
            }

            Assert.True(overLand > 0, "no upper island stacks over or under a high landmass");
        });
    }

    [Fact]
    public void UpperStoreyChunksEqualThePointQueryAcrossSeams() => ForEachSeed(() =>
    {
        var island = IslandsOf(2, 6).OrderByDescending(i => i.Radius).First();
        var cx = (int)MathF.Floor(island.CenterX) >> Chunk.SizeShift;
        var cz = (int)MathF.Floor(island.CenterZ) >> Chunk.SizeShift;
        var solid = 0;
        for (var dcx = -1; dcx <= 0; dcx++)
        for (var dcz = -1; dcz <= 0; dcz++)
        for (var cy = island.Floor >> Chunk.SizeShift; cy <= island.Ceiling >> Chunk.SizeShift; cy++)
        {
            var chunk = Generate(cx + dcx, cy, cz + dcz);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var wx = (cx + dcx) * Chunk.Size + x;
                var wy = cy * Chunk.Size + y;
                var wz = (cz + dcz) * Chunk.Size + z;
                var block = chunk.GetLocalBlock(x, y, z);
                if (block != BlockType.Air) solid++;
                if (RuinPlacement.SkyRuinOwns(wx, wy, wz)) continue;
                Assert.Equal(ExpectedSky(wx, wy, wz), block);
            }
        }

        Assert.True(solid > 0, $"the chunks round {island} hold nothing");
    }, seeds: 1);

    // What the sky holds at a cell high over every column's ground: a sky tree's cell of any storey over the flora,
    // else the island point query
    private static ushort ExpectedSky(int x, int y, int z)
    {
        var island = SkyIslandGenerator.BlockAt(x, y, z);
        for (var storey = 0; storey < SkyStoreys.Count; storey++)
        {
            var tree = SkyTrees.TreeOf(SkyTrees.CellOf(x), SkyTrees.CellOf(z), storey);
            if (tree == null || y < tree.MinY || y > tree.MaxY || BlockType.IsSolid(island)) continue;
            foreach (var cell in tree.Cells)
                if (cell.X == x && cell.Y == y && cell.Z == z)
                    return cell.Block;
        }
        return island;
    }

    // How far an island stands clearly in view among the islands: where the sky haze's squared ramp reaches half
    private static readonly int ClearSight = (int)(SkyConfig.SkyHazeNearBlocks
        + (SkyConfig.SkyHazeFarBlocks - SkyConfig.SkyHazeNearBlocks) * MathF.Sqrt(0.5f));

    // The islands an eye sees clearly (the load sphere, or the far LOD past it) well above or below its own height
    private static (int Above, int Below, int AboveHeights) Around(Vector3 eye, int clearance)
    {
        var view = ClearSight;
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands((int)eye.X - view, (int)eye.Z - view, (int)eye.X + view, (int)eye.Z + view, islands);
        int above = 0, below = 0;
        var heights = new HashSet<int>();
        foreach (var island in islands)
        {
            var center = new Vector3(island.CenterX, island.BaseY, island.CenterZ);
            if (Vector3.Distance(center, eye) > view) continue;
            if (island.BaseY > eye.Y + clearance)
            {
                above++;
                heights.Add((island.BaseY - (int)eye.Y) / 40);
            }
            else if (island.BaseY < eye.Y - clearance) below++;
        }
        return (above, below, heights.Count);
    }

    [Fact]
    public void FromAnOrdinaryFirstBandIslandSeveralIslandsShowOverheadAtDifferentHeights()
    {
        // The design requirement: standing on most islands of the first band, a landmass's land included, a player sees
        // several islands overhead within the load sphere, at more than one height
        ForEachSeed(() =>
        {
            int spots = 0, served = 0;
            for (var x = -2400; x <= 2400; x += 200)
            for (var z = -2400; z <= 2400; z += 200)
            {
                if (!SkyIslandGenerator.TryGetColumn(x, z, out var island, out _, out var top) || island.Storey != 0) continue;
                spots++;
                var (above, _, heights) = Around(new Vector3(x, top + 2, z), 30);
                if (above >= 6 && heights >= 3) served++;
            }

            Assert.True(spots >= 40, $"only {spots} island spots");
            Assert.True(served >= spots * 0.9f, $"only {served} of {spots} island spots see several islands overhead");
        });
    }

    [Fact]
    public void TheMiddleOfTheSkyHasIslandsAboveAndBelow()
    {
        ForEachSeed(() =>
        {
            int points = 0, served = 0;
            var middle = (SkyIslandConfig.FirstStoreyTopY + WorldGenerationConfig.SkyIslandTopY) / 2;
            for (var x = -2400; x <= 2400; x += 300)
            for (var z = -2400; z <= 2400; z += 300)
            {
                points++;
                var (above, below, _) = Around(new Vector3(x, middle, z), 30);
                if (above >= 5 && below >= 5) served++;
            }

            Assert.True(served >= points * 0.9f, $"only {served} of {points} mid-sky points have islands above and below");
        });
    }

    [Fact]
    public void TheHighLandmassesAreFewerThanTheFirstBandsAndGrowRarerWithHeight()
    {
        ForEachSeed(() =>
        {
            const int Cells = 12;
            var high = HighLandmasses(Cells);
            var first = 0;
            for (var gx = -Cells; gx <= Cells; gx++)
            for (var gz = -Cells; gz <= Cells; gz++)
                if (SkyLandmasses.TryGetLandmass(gx, gz, out _))
                    first++;

            Assert.InRange(high.Count, 1, first - 1);
            var middle = (SkyStoreys.LandmassBottom(SkyStoreys.HighLandmasses) + SkyStoreys.LandmassTop(SkyStoreys.HighLandmasses)) / 2;
            Assert.True(high.Count(l => l.BaseY < middle) > high.Count(l => l.BaseY >= middle),
                "the high landmasses are not mostly low");
        });
    }

    [Fact]
    public void TheFarScannerReadsEveryUpperChunkAnIslandWritesIn() => ForEachSeed(() =>
    {
        var firstHi = SkyIslandConfig.FirstStoreyTopY >> Chunk.SizeShift;
        var topHi = WorldGenerationConfig.SkyIslandTopY >> Chunk.SizeShift;
        Assert.True(topHi - firstHi <= 64, "the upper rows no longer fit the scanner's mask");
        var written = 0;
        foreach (var island in IslandsOf(3, 3).Take(6))
        {
            var cx = (int)MathF.Floor(island.CenterX) >> Chunk.SizeShift;
            var cz = (int)MathF.Floor(island.CenterZ) >> Chunk.SizeShift;
            var rows = LodFarScanner.UpperSkyRows(cx, cz, firstHi);
            for (var cy = firstHi + 1; cy <= topHi; cy++)
            {
                if (Generate(cx, cy, cz).SolidCount == 0) continue;
                written++;
                Assert.True((rows & (1UL << (cy - firstHi - 1))) != 0, $"chunk {cx},{cy},{cz} holds land the scanner skips");
            }
        }

        Assert.True(written > 0);
    });

    [Fact]
    public void AHighLandmassIsTheZoneOnlyOfWhatStandsAtItsHeight()
    {
        // A mob on a high landmass is in a zone there (its storey's); one in the first band under it never takes a high
        // landmass for its zone
        ForEachSeed(() =>
        {
            var landmasses = HighLandmasses(4);
            var centers = landmasses.Select(l => (l.CenterX, l.CenterZ)).ToHashSet();
            var checkedOne = false;
            foreach (var landmass in landmasses)
            {
                if (!SkyIslandGenerator.TryGetColumn(landmass, (int)landmass.CenterX, (int)landmass.CenterZ, out _, out var top)) continue;
                var aloft = SkyIslands.ZoneAt(landmass.CenterX, top + 1, landmass.CenterZ);
                Assert.True(aloft.InZone, $"{landmass} is no zone at its top");
                Assert.Equal(SkyIslands.ZoneAt(landmass.CenterX, landmass.CenterZ, landmass.Storey), aloft);
                var below = SkyIslands.ZoneAt(landmass.CenterX, SkyIslandConfig.FirstStoreyTopY - 20, landmass.CenterZ);
                Assert.DoesNotContain((below.CenterX, below.CenterZ), centers);
                checkedOne = true;
            }

            Assert.True(checkedOne);
        });
    }

    [Fact]
    public void ALegacyWorldBuildsTheFirstBandAlone()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            var islands = new List<SkyIsland>();
            SkyIslands.CollectIslands(-1500, -1500, 1500, 1500, islands);
            Assert.NotEmpty(islands);
            Assert.All(islands, island => Assert.Equal(0, island.Storey));

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            islands.Clear();
            SkyIslands.CollectIslands(-1500, -1500, 1500, 1500, islands);
            Assert.Contains(islands, island => island.Storey > 0);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}
