using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Hell.BasaltRuins;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Hell.BasaltRuins;

/// <summary>
/// The basalt ruins (<see cref="BasaltRuinPlacement"/>, <see cref="BasaltRuinGenerator"/>, <see cref="BasaltRuinDecay"/>):
/// a ruin only stands in a hall's core and inside its own layer; the stamp equals the point query across every chunk seam
/// and writes nothing outside the ruin; rubble always rests on a standing full block; a ground floor chest always survives;
/// and the collapse takes more of each floor up, so the top floor keeps the least.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BasaltRuinTests
{
    public BasaltRuinTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    private static List<BasaltRuinSite> Sites(int layer, int want)
    {
        var sites = new List<BasaltRuinSite>();
        for (var r = 0; r < 40 && sites.Count < want; r++)
        for (var cx = -r; cx <= r && sites.Count < want; cx++)
        for (var cz = -r; cz <= r && sites.Count < want; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != r) continue;
            if (BasaltRuinPlacement.SiteOf(cx, cz, layer) is { } site) sites.Add(site);
        }

        Assert.True(sites.Count > 0, $"no basalt ruin found in layer {layer}");
        return sites;
    }

    [Fact]
    public void ARuinStandsInAHallCoreInsideItsOwnLayer()
    {
        foreach (var layer in new[] { 0, 2, 5 })
        foreach (var site in Sites(layer, 12))
        {
            Assert.True(HellHalls.InCore(site.CenterX, layer, site.CenterZ));
            Assert.Equal(layer, HellGenerator.LayerIndex(site.BottomY));
            Assert.Equal(layer, HellGenerator.LayerIndex(site.TopY));
            Assert.InRange(site.Layout.Floors, 1, 3);
        }
    }

    [Fact]
    public void TheStampEqualsThePointQueryAcrossChunkSeams()
    {
        const ushort sentinel = 1;
        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var wrote = 0;
        foreach (var site in Sites(1, 2))
        for (var x0 = Floor(site.MinX - 1); x0 <= site.MaxX + 1; x0 += Chunk.Size)
        for (var z0 = Floor(site.MinZ - 1); z0 <= site.MaxZ + 1; z0 += Chunk.Size)
        for (var y0 = Floor(site.BottomY - 1); y0 <= site.TopY + 1; y0 += Chunk.Size)
        {
            Array.Fill(blocks, sentinel);
            byte[]? state = null;
            BasaltRuinPlacement.Stamp(blocks, ref state, x0, y0, z0);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var i = Chunk.Idx(x, y, z);
                var cell = BasaltRuinGenerator.CellAt(x0 + x, y0 + y, z0 + z, site.Layer);
                if (cell < 0)
                {
                    Assert.Equal(sentinel, blocks[i]);
                    continue;
                }
                Assert.Equal(StructureCell.BlockOf(cell), blocks[i]);
                Assert.Equal(StructureCell.StateOf(cell), state?[i] ?? 0);
                wrote++;
            }
        }

        Assert.True(wrote > 0);
    }

    private static int Floor(int v) => v >> Chunk.SizeShift << Chunk.SizeShift;

    [Fact]
    public void RubbleAlwaysRestsOnAStandingFullBlock()
    {
        var pebbles = ContentRegistry.RequireBlock("basalt_pebble_pile").Id;
        var seen = 0;
        foreach (var site in Sites(1, 10))
        {
            var l = site.Layout;
            for (var x = l.MinX; x <= l.MaxX; x++)
            for (var z = l.MinZ; z <= l.MaxZ; z++)
            for (var y = 1; y < l.Height; y++)
            {
                var cell = BasaltRuinDecay.CellAt(site, x, y, z);
                if (cell < 0 || StructureCell.BlockOf(cell) != pebbles) continue;
                seen++;
                var below = BasaltRuinDecay.CellAt(site, x, y - 1, z);
                Assert.True(below >= 0 && BlockType.IsGreedy(StructureCell.BlockOf(below)));
            }
        }

        Assert.True(seen > 0, "no ruin holds a pebble pile");
    }

    [Fact]
    public void AGroundFloorChestAlwaysSurvivesTheCollapse()
    {
        var seen = 0;
        foreach (var site in Sites(1, 20))
        {
            var l = site.Layout;
            for (var x = l.MinX; x <= l.MaxX; x++)
            for (var z = l.MinZ; z <= l.MaxZ; z++)
            {
                var cell = l.CellAt(x, 1, z);
                if (cell < 0 || BlockType.ById[StructureCell.BlockOf(cell)]?.Chest == null) continue;
                seen++;
                Assert.Equal(cell, BasaltRuinDecay.CellAt(site, x, 1, z));
            }
        }

        Assert.True(seen > 0, "no ruin's ground floor holds a chest");
    }

    [Fact]
    public void TheCollapseTakesMoreOfEachFloorUp()
    {
        var kept = new long[3];
        var total = new long[3];
        foreach (var site in Enumerable.Range(0, 4).SelectMany(layer => Sites(layer, 40)))
        {
            var l = site.Layout;
            for (var y = 1; y < l.Height; y++)
            {
                var floor = Math.Min((y - 1) / (l.FloorHeight - 1), l.Floors - 1);
                for (var x = l.MinX; x <= l.MaxX; x++)
                for (var z = l.MinZ; z <= l.MaxZ; z++)
                {
                    var cell = l.CellAt(x, y, z);
                    if (cell < 0 || StructureCell.BlockOf(cell) == BlockType.Air) continue;
                    total[floor]++;
                    var after = BasaltRuinDecay.CellAt(site, x, y, z);
                    if (StructureCell.BlockOf(after) != BlockType.Air) kept[floor]++;
                }
            }
        }

        Assert.True(total[2] > 0, "no sampled ruin has three floors");
        var share = Enumerable.Range(0, 3).Select(f => (double)kept[f] / total[f]).ToArray();
        Assert.True(share[0] > share[1] && share[1] > share[2], $"kept shares {string.Join(", ", share.Select(s => s.ToString("F2")))}");
        Assert.True(share[0] < 1.0, "the ground floor lost nothing");
    }
}
