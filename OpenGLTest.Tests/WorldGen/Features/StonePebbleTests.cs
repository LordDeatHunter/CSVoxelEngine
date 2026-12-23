using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// The stone pebbles: a mined stone breaks into its cobble, and crushed (the quern, a hammer) into the pebbles that press
/// back into exactly one of that cobble; a pile of them drops what it holds, and the stone scatter lays the surface's own pile, commoner than flint, in Dynamic worlds only.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StonePebbleTests : IDisposable
{
    public StonePebbleTests() => TestContent.EnsureLoaded();

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    /// <summary>Every stone pile: a pebble-renderer pile of one rock that some surface scatters.</summary>
    private static BlockType[] StonePiles() =>
        BlockType.SurfacePebblePileById.Where(id => id != BlockType.Air).Distinct().Select(id => BlockType.ById[id]!).ToArray();

    /// <summary>The item that builds a pile up: its place_stack block.</summary>
    private static Item PebbleOf(BlockType pile) =>
        ItemRegistry.All.Single(i => i.UseAction == ItemUseAction.PlaceStack && i.UseBlockId == pile.Id);

    /// <summary>Whether <paramref name="recipe"/> takes exactly what one <paramref name="crush"/> throws out: its result
    /// at its count and each byproduct at its count, nothing else.</summary>
    private static bool TakesExactly(CraftingRecipe recipe, CrushRecipe crush)
    {
        var outputs = crush.Byproducts.Prepend((crush.ResultId, crush.ResultCount)).ToArray();
        return recipe.Ingredients.Length == outputs.Length
               && outputs.All(o => recipe.Ingredients.Any(i => i.Accepts(o.Item1) && i.Count == o.Item2));
    }

    private static List<ushort> Roll(LootTable table, int count = 0)
    {
        var into = new List<ushort>();
        table.Roll(new LootContext(0, 0, 0, count), into);
        return into;
    }

    [Fact]
    public void AStoneMinesIntoOneCobbleAndCrushesIntoThePebblesThatPressBackIntoOne()
    {
        var piles = StonePiles();
        Assert.NotEmpty(piles);
        foreach (var pile in piles)
        {
            var pebble = PebbleOf(pile);
            var press = Assert.Single(ContentRegistry.CraftingRecipes,
                r => r.Ingredients.Length == 1 && r.Ingredients[0].Accepts(pebble.Id));
            Assert.NotNull(BlockType.ById[press.ResultId]);

            // Every rock the quern grinds into this pebble gives exactly one press's worth, and mined whole it drops
            // the very cobble that everything the crush throws out (the pebbles and any byproduct, an overgrown
            // stone's vine) crafts back into: crushing neither makes nor loses stone
            var rocks = ContentRegistry.CrushRecipes.Where(r => r.ResultId == pebble.Id).ToArray();
            Assert.NotEmpty(rocks);
            foreach (var crush in rocks)
            {
                Assert.Equal(press.Ingredients[0].Count, crush.ResultCount);
                var back = Assert.Single(ContentRegistry.CraftingRecipes, r => TakesExactly(r, crush));
                var rock = BlockType.ById[crush.InputId]!;
                Assert.Equal([back.ResultId], Roll(rock.LootTable!));
            }
        }
    }

    [Fact]
    public void APileDropsThePebblesItHoldsAndNeverMixesInASecondRock()
    {
        foreach (var pile in StonePiles())
        {
            var pebble = PebbleOf(pile).Id;
            Assert.False(pile.HasPileSecondary, pile.Name);
            for (var held = 1; held <= pile.StackMax; held++)
                Assert.Equal(Enumerable.Repeat(pebble, held), Roll(pile.LootTable!, held));
        }
    }

    [Fact]
    public void StonePebblesLieOnMoreOfARockySurfaceThanFlintDoes()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var flint = PebbleGenerator.PebbleBlock;
        var ownPile = BlockType.SurfacePebblePileOf(stone);
        Assert.NotEqual(BlockType.Air, ownPile);

        int flints = 0, stones = 0;
        for (var x = -512; x < 512; x += 3)
        for (var z = -512; z < 512; z += 3)
        {
            var pile = PebbleGenerator.PileAt(x, z, stone);
            if (pile == flint) flints++;
            else if (pile == ownPile) stones++;
            else Assert.Equal(BlockType.Air, pile);
        }
        Assert.True(flints > 0, "flint still lies on rock");
        Assert.True(stones > flints, $"stone pebbles ({stones}) must be commoner than flint ({flints})");
    }

    [Fact]
    public void ALegacyWorldKeepsItsFrozenScatterWithoutStonePebbles()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var ownPile = BlockType.SurfacePebblePileOf(stone);
        for (var x = -256; x < 256; x += 3)
        for (var z = -256; z < 256; z += 3)
            Assert.NotEqual(ownPile, PebbleGenerator.PileAt(x, z, stone));
    }
}
