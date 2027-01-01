using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Structures;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Structures;

/// <summary>Where battle towers stand and what they write (<see cref="TowerPlacement"/>, <see
/// cref="TowerGenerator"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TowerPlacementTests
{
    private const int Window = 4;
    private readonly ITestOutputHelper _output;

    public TowerPlacementTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    private static TowerSite Nearest()
    {
        Assert.True(TowerPlacement.TryFindNearest(0, 0, Window, out var site), "no tower within the window");
        return site;
    }

    /// <summary>Every tower of the cells within <see cref="Window"/> of the origin's cell.</summary>
    private static List<TowerSite> SitesNearOrigin()
    {
        var sites = new List<TowerSite>();
        for (var cx = -Window; cx <= Window; cx++)
        for (var cz = -Window; cz <= Window; cz++)
            if (TowerPlacement.TryGetSite(cx, cz, out var site))
                sites.Add(site);
        return sites;
    }

    [Fact]
    public void SitesRepeatPerCellAndFollowTheSeed()
    {
        var first = Signature(SitesNearOrigin());
        TowerPlacement.ResetCache();
        Assert.Equal(first, Signature(SitesNearOrigin()));

        try
        {
            WorldSeed.Apply(WorldSeed.Default + 4242);
            Assert.NotEqual(first, Signature(SitesNearOrigin()));
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static string Signature(IEnumerable<TowerSite> sites) => string.Join(";", sites.Select(s =>
        $"{s.CellX},{s.CellZ},{s.CenterX},{s.CenterZ},{s.GroundY},{s.Radius},{s.Floors},{s.Turns},{s.Palette.Brick}," +
        $"{s.Altar.Name}/{s.AltarTurns}," + string.Join("|", s.FloorTemplates.Select((t, k) => $"{t.Name}/{s.FloorTurns[k]}"))));

    [Fact]
    public void ThePointQueryEqualsTheStampAcrossEveryFootprintChunk()
    {
        var s = Nearest();
        const int volume = Chunk.Size * Chunk.Size * Chunk.Size;
        var wrote = 0;
        var chests = 0;
        (int X, int Y, int Z)? seam = null;
        for (var cx = s.MinChunkX; cx <= s.MaxChunkX; cx++)
        for (var cy = s.MinChunkY; cy <= s.MaxChunkY; cy++)
        for (var cz = s.MinChunkZ; cz <= s.MaxChunkZ; cz++)
        {
            var blocks = new ushort[volume];
            byte[]? state = null;
            int x0 = cx * Chunk.Size, y0 = cy * Chunk.Size, z0 = cz * Chunk.Size;
            TowerPlacement.Stamp(blocks, ref state, x0, y0, z0);
            var chunkWrote = 0;
            var chunkSkipped = 0;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var cell = TowerGenerator.CellAt(x0 + x, y0 + y, z0 + z);
                var i = Chunk.Idx(x, y, z);
                var stamped = blocks[i];
                var stampedState = state?[i] ?? 0;
                if (cell < 0)
                {
                    chunkSkipped++;
                    Assert.Equal(0, stamped);
                    Assert.Equal(0, stampedState);
                    continue;
                }
                chunkWrote++;
                Assert.Equal(StructureCell.BlockOf(cell), stamped);
                Assert.Equal(StructureCell.StateOf(cell), stampedState);
                if (stamped != TowerPalette.ChestBlock) continue;
                // A chest carries the tier of the floor it stands on, or the roof's treasure tier
                chests++;
                var wy = y0 + y;
                var tier = wy < s.RoofY ? (wy - s.GroundY) / WorldGenerationConfig.TowerFloorHeight : TowerSite.TreasureTier;
                Assert.Equal(tier, ChestProfile.TierOf(stampedState));
            }
            wrote += chunkWrote;
            if (seam == null && chunkWrote > 0 && chunkSkipped > 0) seam = (x0, y0, z0);
        }
        Assert.True(wrote > 0);
        Assert.True(chests > 0, "the stamp wrote no chest, so no chest state was compared");
        Assert.NotNull(seam);

        // A seam chunk over junk: unwritten cells keep it, written cells get their exact state, zero included
        const ushort junkId = 1;
        const byte junkState = 0x5A;
        var (sx0, sy0, sz0) = seam.Value;
        var junk = Enumerable.Repeat(junkId, volume).ToArray();
        byte[]? junkStates = Enumerable.Repeat(junkState, volume).ToArray();
        TowerPlacement.Stamp(junk, ref junkStates, sx0, sy0, sz0);
        var written = 0;
        var kept = 0;
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var cell = TowerGenerator.CellAt(sx0 + x, sy0 + y, sz0 + z);
            var i = Chunk.Idx(x, y, z);
            if (cell < 0)
            {
                kept++;
                Assert.Equal(junkId, junk[i]);
                Assert.Equal(junkState, junkStates![i]);
                continue;
            }
            written++;
            Assert.Equal(StructureCell.BlockOf(cell), junk[i]);
            Assert.Equal(StructureCell.StateOf(cell), junkStates![i]);
        }
        Assert.True(written > 0 && kept > 0, "the seam chunk should be partly covered");
    }

    [Fact]
    public void EveryFloorHasPileSpotsOnItsSlabThatTheStampNeverWrites()
    {
        foreach (var s in TowerSiteFixture.SyntheticSites())
        for (var k = 0; k < s.Floors; k++)
        {
            var piles = s.PileCells(k);
            Assert.NotEmpty(piles);
            Assert.Equal(piles.Count, piles.Distinct().Count());
            foreach (var (x, y, z) in piles)
            {
                var cell = TowerGenerator.CellAt(s, x, y, z);
                Assert.True(cell < 0 || StructureCell.BlockOf(cell) != TowerPalette.PileSpotBlock);
                Assert.Equal(s.FloorY(k) + 1, y);
            }
        }
    }

    [Fact]
    public void EveryPaletteBrickIsUnbreakableAndCoversTheSky()
    {
        foreach (var palette in TowerPalette.All)
        {
            Assert.True(BlockType.IsUnbreakable(palette.Brick));
            Assert.False(BlockType.IsUnbreakable(palette.Step));
            Assert.True(BlockType.CoversSkyById[palette.Brick]);
            Assert.False(BlockType.CoversSkyById[palette.Step]);
        }

        // ...while nothing the collapse leaves covers the sky, so a ruin lets the sun back in: a slice through the
        // nearest tower's center, from its foundation to its top
        var s = Nearest();
        var ruinWrites = 0;
        for (var x = s.CenterX - s.Radius; x <= s.CenterX + s.Radius; x++)
        for (var y = s.BottomY; y <= s.TopY; y++)
        {
            var ruin = TowerRuin.RuinAt(s, x, y, s.CenterZ, out _);
            if (ruin < 0) continue;
            ruinWrites++;
            Assert.False(BlockType.CoversSkyById[StructureCell.BlockOf(ruin)], $"the ruin writes a covering block at ({x}, {y})");
        }
        Assert.True(ruinWrites > 0, "the slice crossed no ruin cell");
        Assert.Equal(TowerPalette.DefaultBrick, TowerPalette.For(Biome.Forest).Brick);
        Assert.Equal(TowerPalette.For(Biome.Frozen), TowerPalette.For(Biome.Taiga));
        Assert.NotEqual(TowerPalette.For(Biome.Forest), TowerPalette.For(Biome.Taiga));
        Assert.NotEqual(TowerPalette.For(Biome.Forest), TowerPalette.For(Biome.Desert));
        Assert.NotEqual(TowerPalette.For(Biome.Desert), TowerPalette.For(Biome.Taiga));
        Assert.Equal(ContentRegistry.RequireBlock("tower_bricks_sandstone").Id, TowerPalette.For(Biome.Desert).Brick);
        Assert.Equal(ContentRegistry.RequireBlock("tower_bricks_frost").Id, TowerPalette.For(Biome.Frozen).Brick);
    }
}
