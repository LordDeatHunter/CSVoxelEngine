using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The hammer as a mining tool: it mines rock like a pickaxe of its power, at its own mining pace rather than its slow
/// anvil blow, and what it breaks drops crushed, each drop a quern recipe takes turned into that recipe's result.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class HammerMiningTests : IDisposable
{
    private SupportTestWorld? _world;

    public HammerMiningTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose() => _world?.Dispose();

    private static IEnumerable<Item> Hammers =>
        ContentRegistry.Tags["hammer"].Select(id => ItemRegistry.TryGet(id)!);

    [Fact]
    public void EveryHammerCanBeCraftedAtAStation()
    {
        foreach (var hammer in Hammers)
            Assert.Contains(ContentRegistry.Recipes, r => r.ResultId == hammer.Id);
    }

    [Fact]
    public void AHammerMinesRockExactlyWhenItIsInThePickaxeTag()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var rockHammers = 0;
        foreach (var hammer in Hammers)
        {
            // Its mining pace is its own, far quicker than the blow it works an anvil with
            Assert.True(Mining.BlockHitGapMs(hammer) < Mining.HitGapMs(hammer), hammer.Name);
            if (!ContentRegistry.IsInTag("pickaxe", hammer.Id))
            {
                // A soft head (the copper hammer) is no pickaxe and breaks no rock
                Assert.False(Mining.CanMine(stone, hammer), hammer.Name);
                continue;
            }
            rockHammers++;
            Assert.True(Mining.CanMine(stone, hammer), hammer.Name);
            Assert.True(Mining.HitDamage(stone, hammer) > 0f, hammer.Name);
        }
        Assert.True(rockHammers > 0, "no hammer mines rock");
    }

    [Fact]
    public void CrushingTurnsEveryQuernInputIntoItsResultAndLeavesTheRest()
    {
        var recipe = ContentRegistry.CrushRecipes.First();
        var plain = ContentRegistry.RequireItem("branch").Id;
        Assert.Null(ContentRegistry.CrushRecipeForInput(plain));
        var loot = new List<ushort> { recipe.InputId, plain };

        DropManager.Crush(loot);

        Assert.Equal(recipe.ResultCount, loot.Count(id => id == recipe.ResultId));
        Assert.DoesNotContain(recipe.InputId, loot);
        Assert.Contains(plain, loot);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHammerBreakDropsTheOreCrushedAndAPickaxeBreakDropsItWhole(bool hammer)
    {
        _world = new SupportTestWorld();
        var ore = ContentRegistry.RequireBlock("malachite_ore").Id;
        var chunk = ContentRegistry.RequireItem("malachite_ore").Id;
        var crushed = ContentRegistry.CrushRecipeForInput(chunk)!.ResultId;
        var tool = ContentRegistry.RequireItem(hammer ? "bronze_hammer" : "bronze_pickaxe").Id;
        var inventory = _world.Player.Inventory;
        Assert.True(inventory.Add(tool));
        Assert.True(inventory.PickBlock(tool) && inventory.HeldItem?.Id == tool);

        var (x, y, z) = (6, _world.Top + 1, 6);
        _world.Load(x, y, z);
        _world.Set(x, y, z, ore);
        Assert.True(_world.Break(x, y, z));

        Assert.Equal(hammer, _world.World.Drops.Any(d => d.BlockId == crushed));
        Assert.Equal(!hammer, _world.World.Drops.Any(d => d.BlockId == chunk));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AHammerCrushesAStoneIntoWhatTheQuernGrindsItIntoAndAPickaxeLeavesItsCobble(bool hammer)
    {
        _world = new SupportTestWorld();
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var crush = ContentRegistry.CrushRecipeForInput(stone)!;
        var tool = ContentRegistry.RequireItem(hammer ? "bronze_hammer" : "bronze_pickaxe").Id;
        var inventory = _world.Player.Inventory;
        Assert.True(inventory.Add(tool));
        Assert.True(inventory.PickBlock(tool) && inventory.HeldItem?.Id == tool);

        var (x, y, z) = (6, _world.Top + 1, 6);
        _world.Load(x, y, z);
        _world.Set(x, y, z, stone);
        Assert.True(_world.Break(x, y, z));

        var drops = _world.World.Drops.Select(d => d.BlockId).ToArray();
        if (hammer)
            Assert.Equal(Enumerable.Repeat(crush.ResultId, crush.ResultCount), drops);
        else
            Assert.DoesNotContain(crush.ResultId, drops);
    }

    [Fact]
    public void AHammerBreakThrowsOutTheResultAndEveryByproductOfTheBlocksQuernRecipe()
    {
        var recipe = ContentRegistry.CrushRecipes.First(r => r.Byproducts.Count > 0 && BlockType.ById[r.InputId] != null);
        _world = new SupportTestWorld();
        var tool = ContentRegistry.RequireItem("bronze_hammer").Id;
        var inventory = _world.Player.Inventory;
        Assert.True(inventory.Add(tool));
        Assert.True(inventory.PickBlock(tool) && inventory.HeldItem?.Id == tool);

        var (x, y, z) = (6, _world.Top + 1, 6);
        _world.Load(x, y, z);
        _world.Set(x, y, z, recipe.InputId);
        Assert.True(_world.Break(x, y, z));

        var expected = Enumerable.Repeat(recipe.ResultId, recipe.ResultCount)
            .Concat(recipe.Byproducts.SelectMany(b => Enumerable.Repeat(b.Id, b.Count)))
            .Order();
        Assert.Equal(expected, _world.World.Drops.Select(d => d.BlockId).Order());
    }
}
