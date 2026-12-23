using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>
/// The scattered cave dressing's rules on hand-built chunks: loam only on the cave faces of grassy land near the
/// surface (never a wall open to the sky, never deep, never under bare land); vines only where a ceiling or a vine
/// holds them, in the biomes that grow them; webs only in corners under a ceiling, below their cover and in batches;
/// ice only in the frozen caves, one cell deep.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveDressingTests
{
    private const int Size = Chunk.Size;
    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    public CaveDressingTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    private static ColumnData Column(int height, Biome biome)
    {
        var heights = new int[Size * Size];
        Array.Fill(heights, height);
        var biomes = new Biome[Size * Size];
        Array.Fill(biomes, biome);
        return new ColumnData(heights, new byte[Size * Size], new float[Size * Size], new float[Size * Size], biomes);
    }

    // A chunk of one rock with a tunnel three high and wide along x, so it has floors, ceilings, walls and corners
    private static ushort[] Tunneled(ushort rock)
    {
        var blocks = new ushort[Chunk.BlockCount];
        Array.Fill(blocks, rock);
        for (var x = 2; x < Size - 2; x++)
        for (var dy = 0; dy < 3; dy++)
        for (var dz = 0; dz < 3; dz++)
            blocks[Chunk.Idx(x, 6 + dy, 6 + dz)] = BlockType.Air;
        return blocks;
    }

    private static int Count(ushort[] blocks, ushort id)
    {
        var n = 0;
        foreach (var b in blocks)
            if (b == id) n++;
        return n;
    }

    private static IEnumerable<(int X, int Y, int Z)> Cells(ushort[] blocks, ushort id)
    {
        for (var x = 0; x < Size; x++)
        for (var y = 0; y < Size; y++)
        for (var z = 0; z < Size; z++)
            if (blocks[Chunk.Idx(x, y, z)] == id) yield return (x, y, z);
    }

    [Fact]
    public void LoamDressesOnlyTheCaveFacesOfGrassyLandNearTheSurface()
    {
        var stone = Id("stone");
        var dirt = Id("dirt");
        var grass = Id("grass");

        // Right under a forest's surface: floors are grass, other faces dirt, and the rock behind them stays stone
        var blocks = Tunneled(stone);
        CaveDressing.Stamp(blocks, Column(Size + 2, Biome.Forest), null, 0, 0, 0);
        Assert.True(Count(blocks, grass) > 0 && Count(blocks, dirt) > 0);
        foreach (var (x, y, z) in Cells(blocks, grass))
            Assert.False(BlockType.Occludes(blocks[Chunk.Idx(x, y + 1, z)]), "a grass floor lies under open cave");
        Assert.Equal(stone, blocks[Chunk.Idx(0, 0, 0)]);
        Assert.Equal(stone, blocks[Chunk.Idx(Size - 1, 0, Size - 1)]);

        // The same caves far under the surface, and under a desert, keep their stone
        var deep = Tunneled(stone);
        CaveDressing.Stamp(deep, Column(Size + 400, Biome.Forest), null, 0, 0, 0);
        Assert.Equal(0, Count(deep, grass) + Count(deep, dirt));
        var arid = Tunneled(stone);
        CaveDressing.Stamp(arid, Column(Size + 2, Biome.Desert), null, 0, 0, 0);
        Assert.Equal(0, Count(arid, grass) + Count(arid, dirt));
    }

    [Fact]
    public void AWallOpenToTheSkyKeepsItsStone()
    {
        var stone = Id("stone");
        // A cliff: the columns x < 8 are a plateau, the rest lie far below, so the plateau's wall faces open sky
        var heights = new int[Size * Size];
        var blocks = new ushort[Chunk.BlockCount];
        for (var x = 0; x < Size; x++)
        for (var z = 0; z < Size; z++)
        {
            heights[(x << Chunk.SizeShift) | z] = x < 8 ? Size - 1 : 3;
            for (var y = 0; y <= (x < 8 ? Size - 1 : 3); y++)
                blocks[Chunk.Idx(x, y, z)] = stone;
        }
        var column = new ColumnData(heights, new byte[Size * Size], new float[Size * Size], new float[Size * Size]);

        CaveDressing.Stamp(blocks, column, null, 0, 0, 0);
        for (var y = 5; y < Size - 1; y++)
            Assert.Equal(stone, blocks[Chunk.Idx(7, y, 8)]);
    }

    [Fact]
    public void VinesHangFromACeilingOrAVineAndOnlyWhereTheyGrow()
    {
        var vine = Id("jungle_vine");
        var blocks = Tunneled(Id("stone"));
        CaveDressing.Stamp(blocks, Column(Size + 2, Biome.Jungle), null, 0, 0, 0);
        Assert.True(Count(blocks, vine) > 0);
        foreach (var (x, y, z) in Cells(blocks, vine))
        {
            var above = blocks[Chunk.Idx(x, y + 1, z)];
            Assert.True(above == vine || BlockType.IsSolid(above), $"the vine cell ({x}, {y}, {z}) hangs from nothing");
        }

        var cold = Tunneled(Id("stone"));
        CaveDressing.Stamp(cold, Column(Size + 2, Biome.Taiga), null, 0, 0, 0);
        Assert.Equal(0, Count(cold, vine));
        var deep = Tunneled(Id("stone"));
        CaveDressing.Stamp(deep, Column(Size + 400, Biome.Jungle), null, 0, 0, 0);
        Assert.Equal(0, Count(deep, vine));
    }

    [Fact]
    public void WebsSitInCornersUnderACeilingInBatchesBelowTheirCover()
    {
        var web = Id("cobweb");
        int webbed = 0, bare = 0;
        // Deep chunks along a line: some lie in a web cluster, most do not
        for (var cx = 0; cx < 120; cx++)
        {
            var blocks = Tunneled(Id("stone"));
            CaveDressing.Stamp(blocks, Column(600, Biome.Desert), null, cx * Size, 0, 0);
            var count = 0;
            foreach (var (x, y, z) in Cells(blocks, web))
            {
                count++;
                Assert.True(BlockType.Occludes(blocks[Chunk.Idx(x, y + 1, z)]), "a web hangs under a ceiling");
                Assert.True(BlockType.Occludes(blocks[Chunk.Idx(x - 1, y, z)]) || BlockType.Occludes(blocks[Chunk.Idx(x + 1, y, z)])
                            || BlockType.Occludes(blocks[Chunk.Idx(x, y, z - 1)]) || BlockType.Occludes(blocks[Chunk.Idx(x, y, z + 1)]),
                    "a web is strung against a wall");
                Assert.True(CaveDressing.WebChanceAt(cx * Size + x, y, z) > 0f);
            }
            if (count > 0) webbed++;
            else bare++;
        }
        Assert.True(webbed > 0, "no chunk of the sample held a web");
        Assert.True(bare > webbed, "webs should leave most of the caves bare");

        // A cave mouth holds none, whatever its cluster
        for (var cx = 0; cx < 40; cx++)
        {
            var shallow = Tunneled(Id("stone"));
            CaveDressing.Stamp(shallow, Column(Size + 2, Biome.Desert), null, cx * Size, 0, 0);
            for (var y = Size + 2 - CaveLifeConfig.WebMinDepth + 1; y < Size; y++)
            for (var x = 0; x < Size; x++)
            for (var z = 0; z < Size; z++)
                Assert.NotEqual(web, shallow[Chunk.Idx(x, y, z)]);
        }
    }

    [Fact]
    public void PotsStandOnCaveFloorsInHoardsBelowTheirCover()
    {
        var pot = Id("clay_pot");
        var urn = Id("clay_urn");
        int potted = 0, bare = 0;
        // Deep chunks along a line: some lie in a hoard, most do not
        for (var cx = 0; cx < 160; cx++)
        {
            var blocks = Tunneled(Id("stone"));
            CaveDressing.Stamp(blocks, Column(600, Biome.Desert), null, cx * Size, 0, 0);
            var count = 0;
            foreach (var (x, y, z) in Cells(blocks, pot).Concat(Cells(blocks, urn)))
            {
                count++;
                var floor = blocks[Chunk.Idx(x, y - 1, z)];
                Assert.True(BlockType.IsSolid(floor) && BlockType.Occludes(floor), $"the pot at ({x}, {y}, {z}) stands on nothing");
                Assert.True(CaveDressing.PotChanceAt(cx * Size + x, y, z) > 0f, "a pot stands outside every hoard");
            }
            if (count > 0) potted++;
            else bare++;
        }
        Assert.True(potted > 0, "no chunk of the sample held a pot");
        Assert.True(bare > potted, "pots should leave most of the caves bare");

        // A cave mouth holds none, whatever its hoard
        for (var cx = 0; cx < 60; cx++)
        {
            var shallow = Tunneled(Id("stone"));
            CaveDressing.Stamp(shallow, Column(Size + 2, Biome.Desert), null, cx * Size, 0, 0);
            Assert.Equal(0, Count(shallow, pot) + Count(shallow, urn));
        }
    }

    [Fact]
    public void IceGlazesOnlyTheFrozenCavesFacesOneCellDeep()
    {
        var ice = Id("ice");
        var frost = Id("frost_stone");
        var frozen = new CaveBiomeMap();
        frozen.SetRun(0, Chunk.BlockCount, CaveBiome.FrozenEcho);

        var iced = 0;
        for (var cx = 0; cx < 90; cx++)
        {
            var blocks = Tunneled(frost);
            var before = (ushort[])blocks.Clone();
            CaveDressing.Stamp(blocks, Column(600, Biome.Frozen), frozen, cx * Size, 0, 0);
            foreach (var (x, y, z) in Cells(blocks, ice))
            {
                iced++;
                Assert.True(CaveDressing.InIceRegion(cx * Size + x, y, z));
                // One cell deep: every ice cell faced open cave before the pass
                Assert.NotEqual(CaveCellRole.Interior, CaveBiomes.RoleAt(before, x, y, z));
            }

            // The same rock outside the frozen caves is never iced
            var plain = Tunneled(frost);
            CaveDressing.Stamp(plain, Column(600, Biome.Frozen), null, cx * Size, 0, 0);
            Assert.Equal(0, Count(plain, ice));
        }
        Assert.True(iced > 0, "no chunk of the sample lay in an ice region");
    }
}
