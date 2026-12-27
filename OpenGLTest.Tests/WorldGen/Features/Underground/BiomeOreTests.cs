using System;
using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>
/// The ores of single lands (<see cref="BiomeOres"/>): each replaces only stone, only in its band and only under a column of
/// its own biomes, its stamp equals its point query, and it follows the seed. The frozen wasteland holds clearly more
/// frostburn and nickel than the taiga. Tin lost its extra in the frozen caves and is still found everywhere else; the
/// frostburn ore needs the iron pickaxe and its shards refine on the anvil into the metal the rimesteel and the rime amulet
/// take.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BiomeOreTests
{
    public BiomeOreTests() => TestContent.EnsureLoaded();

    // A column biome per (x, z) cell: stripes, so every chunk holds all four
    private static Biome StripeAt(int localX) =>
        (localX & 3) switch { 0 => Biome.Frozen, 1 => Biome.Taiga, 2 => Biome.Charred, _ => Biome.Forest };

    [Fact]
    public void EachOreOnlyReplacesStoneUnderItsOwnLandsAndEqualsThePointQuery()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        var biomes = new Biome[Chunk.Size * Chunk.Size];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            biomes[(x << Chunk.SizeShift) | z] = StripeAt(x);

        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        foreach (var ore in BiomeOres.All)
        {
            var oreCells = 0;
            // Chunks across the band's top and bottom edges and its middle
            foreach (var y0 in new[] { ore.MaxY, -64, ore.MinY }.Select(y => (y >> Chunk.SizeShift) << Chunk.SizeShift))
            for (var x0 = 0; x0 < 96; x0 += Chunk.Size)
            for (var z0 = 0; z0 < 96; z0 += Chunk.Size)
            {
                Array.Fill(blocks, stone);
                blocks[Chunk.Idx(1, 1, 1)] = dirt;
                ore.Stamp(blocks, x0, y0, z0, biomes);
                for (var x = 0; x < Chunk.Size; x++)
                for (var y = 0; y < Chunk.Size; y++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var got = blocks[Chunk.Idx(x, y, z)];
                    if (x == 1 && y == 1 && z == 1) { Assert.Equal(dirt, got); continue; }
                    Assert.Equal(ore.HasOre(x0 + x, y0 + y, z0 + z, StripeAt(x)) ? ore.OreBlock : stone, got);
                    if (got != ore.OreBlock) continue;
                    oreCells++;
                    Assert.True(ore.LiesUnder(StripeAt(x)) && StripeAt(x) != Biome.Forest);
                    Assert.InRange(y0 + y, ore.MinY, ore.MaxY);
                }
            }
            Assert.True(oreCells > 0);
        }
    }

    [Fact]
    public void TheFrozenWastelandHoldsClearlyMoreThanTheTaiga()
    {
        foreach (var ore in new[] { BiomeOres.Frostburn, BiomeOres.Nickel })
        {
            int frozen = 0, taiga = 0;
            for (var x = 0; x < 160; x++)
            for (var y = ore.MinY; y <= ore.MaxY; y += 3)
            for (var z = 0; z < 160; z += 2)
            {
                if (ore.HasOre(x, y, z, Biome.Frozen)) frozen++;
                if (ore.HasOre(x, y, z, Biome.Taiga)) taiga++;
            }
            Assert.True(taiga > 0, "the taiga holds none at all");
            Assert.True(frozen > taiga * 2, $"the frozen wasteland ({frozen}) is not clearly richer than the taiga ({taiga})");
        }
    }

    [Fact]
    public void TheVeinsFollowTheSeed()
    {
        try
        {
            var a = Sample();
            WorldSeed.Apply(WorldSeed.Default + 99);
            Assert.NotEqual(a, Sample());
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }

        static string Sample()
        {
            var bits = new char[4096];
            for (var i = 0; i < bits.Length; i++)
                bits[i] = BiomeOres.Nickel.HasOre(i % 64, -40 + i / 1024, i / 64 % 16, Biome.Frozen) ? '1' : '0';
            return new string(bits);
        }
    }

    [Fact]
    public void TheFrozenCavesLostTheirExtraTinAndTinIsStillFoundEverywhere()
    {
        var tin = 0;
        for (var x = 0; x < 128; x++)
        for (var y = WorldGenerationConfig.TinMinY; y <= WorldGenerationConfig.TinMaxY; y += 4)
        for (var z = 0; z < 128; z += 2)
        {
            var plain = TinGenerator.HasOre(x, y, z, CaveBiome.Plain);
            Assert.Equal(plain, TinGenerator.HasOre(x, y, z, CaveBiome.FrozenEcho));
            if (plain) tin++;
        }
        Assert.True(tin > 0);
    }

    [Fact]
    public void TheOreNeedsTheIronPickaxeAndRefinesOnTheAnvilIntoTheCoolingMetal()
    {
        var ore = ContentRegistry.RequireBlock("frostburn_ore");
        Assert.False(Mining.CanMine(ore.Id, ItemOf("bronze_pickaxe")));
        Assert.True(Mining.CanMine(ore.Id, ItemOf("iron_pickaxe")));
        Assert.True(Mining.CanMine(ore.Id, ItemOf("vulcanite_pickaxe")));

        var shard = ContentRegistry.ItemIds["frostburn_shard"];
        Assert.Contains(ore.LootTable.AllEntries(), e => e.Item == shard);
        // Only mined: nothing crafts or forges a shard
        Assert.Null(ContentRegistry.RecipeForResult(shard));
        Assert.Null(ContentRegistry.WorkRecipeForResult(shard));

        var refined = ContentRegistry.ItemIds["refined_frostburn"];
        Assert.Equal(shard, ContentRegistry.WorkRecipeForResult(refined)!.InputId);
        // The refined metal goes into the cooling gear: the amulet, and the ingot the rimesteel is forged from
        Assert.Contains(ContentRegistry.RecipeForResult(ContentRegistry.ItemIds["rime_amulet"])!.Ingredients, i => i.Id == refined);
        var ingot = ContentRegistry.ItemIds["rimesteel_ingot"];
        Assert.Equal(refined, ContentRegistry.WorkRecipeForResult(ingot)!.ExtraId);
        var chain = ContentRegistry.WorkRecipeForResult(ContentRegistry.ItemIds["rimesteel_tunic"])!.InputId;
        Assert.Equal(ingot, ContentRegistry.WorkRecipeForResult(chain)!.InputId);
    }

    private static Item ItemOf(string name) => ContentRegistry.RequireItem(name);
}
