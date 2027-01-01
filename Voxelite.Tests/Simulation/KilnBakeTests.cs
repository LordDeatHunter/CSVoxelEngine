using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// A kiln's bake chamber (recipes/bake) and the fuel each fired structure takes: a lit kiln bakes its charge one unit
/// at a time and keeps the result until collected, a dead fire pauses it, a broken kiln hands everything back, the
/// chamber survives a save, and a structure that names a fuels tag burns nothing outside it.
/// </summary>
public sealed class KilnBakeTests
{
    public KilnBakeTests() => TestContent.EnsureLoaded();

    private static BlockType Kiln => ContentRegistry.RequireBlock("mud_brick_kiln");

    private static CookRecipe AnyBakeRecipe => ContentRegistry.BakeRecipes.First();

    private static (ChunkManager Manager, KilnManager Kilns, DropManager Drops) ConvertedKiln(Vector3 anchor,
        BlockType? kiln = null)
    {
        kiln ??= Kiln;
        var (manager, _) = MeshTestWorld.WalledArea();
        Multiblock.Convert(manager, anchor, 0, kiln, new HashSet<Vector3>());
        var kilns = new KilnManager();
        kilns.Ensure(anchor, 0, kiln.Id);
        return (manager, kilns, new DropManager());
    }

    private static Item AnyFuelFor(KilnManager kilns, Vector3 anchor)
    {
        var tag = kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!.Profile.FuelTag;
        // The longest-burning fuel it takes, so a full hearth outlasts every bake below
        return ItemRegistry.All.Where(i => i.FuelSeconds > 0f && (tag == null || ContentRegistry.IsInTag(tag, i.Id)))
            .MaxBy(i => i.FuelSeconds)!;
    }

    private static void Light(KilnManager kilns, Vector3 anchor, int fuelUnits)
    {
        var fuel = AnyFuelFor(kilns, anchor);
        for (var i = 0; i < fuelUnits; i++)
            Assert.True(kilns.TryAddFuel(anchor, fuel));
        Assert.True(kilns.Ignite(anchor));
    }

    [Fact]
    public void ALitKilnBakesEveryUnitAndKeepsTheResultUntilCollected()
    {
        var recipe = AnyBakeRecipe;
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        for (var i = 0; i < 3; i++)
            Assert.True(kilns.TryLoadBake(anchor, recipe.InputId));

        // Cold, nothing bakes however long it waits
        kilns.Update(recipe.CookSeconds * 10f, manager, drops);
        var output = new List<ushort>();
        Assert.False(kilns.TryCollectBake(anchor, output));

        Light(kilns, anchor, FullHearth(kilns, anchor));
        for (var t = 0f; t < recipe.CookSeconds * 3.5f; t += 0.25f)
            kilns.Update(0.25f, manager, drops);

        Assert.True(kilns.TryCollectBake(anchor, output));
        Assert.Equal(3 * recipe.ResultCount, output.Count);
        Assert.All(output, id => Assert.Equal(recipe.ResultId, id));
        Assert.False(kilns.TryCollectBake(anchor, output));
    }

    // As many fuel units as the hearth holds, which keeps a short test lit throughout
    private static int FullHearth(KilnManager kilns, Vector3 anchor) =>
        kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!.Profile.FuelCap;

    [Fact]
    public void ADeadFirePausesTheUnitRatherThanRestartingIt()
    {
        var recipe = AnyBakeRecipe;
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        Assert.True(kilns.TryLoadBake(anchor, recipe.InputId));
        Light(kilns, anchor, 1);
        var state = kilns.StateAt(2, 2, 2)!;
        state.BurnLeft = recipe.CookSeconds * 0.5f;
        kilns.Update(recipe.CookSeconds * 0.6f, manager, drops);
        Assert.False(state.Lit);
        var progress = state.Bake.Progress01;
        Assert.True(progress > 0f);

        kilns.Update(recipe.CookSeconds * 5f, manager, drops);
        Assert.Equal(progress, state.Bake.Progress01);
    }

    [Fact]
    public void TheChamberTakesOneInputUpToItsCapAndRefusesWhatDoesNotBake()
    {
        var recipe = AnyBakeRecipe;
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, _) = ConvertedKiln(anchor);
        var cap = kilns.StateAt(2, 2, 2)!.Profile.BakeCap;
        Assert.True(cap > 0);

        var unbakeable = ItemRegistry.All.First(i => KilnBakeChamber.RecipeFor(i.Id) == null).Id;
        Assert.False(kilns.TryLoadBake(anchor, unbakeable));
        var taken = 0;
        while (taken <= cap && kilns.TryLoadBake(anchor, recipe.InputId))
            taken++;
        Assert.Equal(cap, taken);

        var other = ContentRegistry.BakeRecipes.FirstOrDefault(r => r.InputId != recipe.InputId);
        if (other == null) return;
        var (_, fresh, _) = ConvertedKiln(anchor);
        Assert.True(fresh.TryLoadBake(anchor, recipe.InputId));
        Assert.False(fresh.TryLoadBake(anchor, other.InputId));
    }

    [Fact]
    public void AKilnWithoutABakeChamberTakesNoBakeInput()
    {
        var furnace = BlockType.Types.Values.First(t => t.Kiln is { BakeCap: 0 });
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, _) = ConvertedKiln(anchor, furnace);
        Assert.False(kilns.TryLoadBake(anchor, AnyBakeRecipe.InputId));
    }

    [Fact]
    public void ABrokenKilnDropsItsUnbakedAndBakedUnits()
    {
        var recipe = AnyBakeRecipe;
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        for (var i = 0; i < 3; i++)
            Assert.True(kilns.TryLoadBake(anchor, recipe.InputId));
        Light(kilns, anchor, FullHearth(kilns, anchor));
        kilns.Update(recipe.CookSeconds * 1.5f, manager, drops);

        kilns.NotifyBlockRemoved(anchor, anchor, drops);

        Assert.Equal(2, drops.Drops.CountOf(recipe.InputId));
        Assert.Equal(recipe.ResultCount, drops.Drops.CountOf(recipe.ResultId));
    }

    [Fact]
    public void TheChamberSurvivesASave()
    {
        var recipe = AnyBakeRecipe;
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        for (var i = 0; i < 2; i++)
            Assert.True(kilns.TryLoadBake(anchor, recipe.InputId));
        Light(kilns, anchor, FullHearth(kilns, anchor));
        kilns.Update(recipe.CookSeconds * 1.25f, manager, drops);
        var before = kilns.StateAt(2, 2, 2)!.Bake;

        var restored = new KilnManager();
        Assert.Equal(0, restored.Restore(kilns.Capture()));
        var after = restored.StateAt(2, 2, 2)!.Bake;
        Assert.Equal(before.InputId, after.InputId);
        Assert.Equal(before.InputCount, after.InputCount);
        Assert.Equal(before.BakeLeft, after.BakeLeft);
        Assert.Equal(before.ResultId, after.ResultId);
        Assert.Equal(before.ResultCount, after.ResultCount);
    }

    [Fact]
    public void ALoadNoRecipeBakesAnymoreComesBackOutOfAnOldKiln()
    {
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops) = ConvertedKiln(anchor);
        Light(kilns, anchor, FullHearth(kilns, anchor));
        // Coal half baked into coke by a kiln from before the coke oven
        var bake = kilns.StateAt(2, 2, 2)!.Bake;
        var coal = ContentRegistry.RequireItem("coal").Id;
        (bake.InputId, bake.InputCount, bake.BakeLeft) = (coal, 3, 5f);

        kilns.Update(30f, manager, drops);

        var output = new List<ushort>();
        Assert.True(kilns.TryCollectBake(anchor, output));
        Assert.Equal(Enumerable.Repeat(coal, 3), output);
        Assert.Equal(0, bake.InputCount);
    }

    [Fact]
    public void AStructureThatNamesItsFuelsBurnsNothingElse()
    {
        var fueled = BlockType.Types.Values.Where(t => t.Kiln?.FuelTag != null).ToList();
        Assert.NotEmpty(fueled);
        foreach (var type in fueled)
        {
            var anchor = new Vector3(2, 2, 2);
            var (_, kilns, _) = ConvertedKiln(anchor, type);
            var tag = type.Kiln!.FuelTag!;
            var outside = ItemRegistry.All.First(i => i.FuelSeconds > 0f && !ContentRegistry.IsInTag(tag, i.Id));
            var inside = ItemRegistry.All.First(i => i.FuelSeconds > 0f && ContentRegistry.IsInTag(tag, i.Id));
            Assert.False(kilns.TryAddFuel(anchor, outside));
            Assert.True(kilns.TryAddFuel(anchor, inside));
        }
    }

    [Fact]
    public void WhateverCooksOnACampfireBakesTheSameInAKilnAndNoSlower()
    {
        Assert.NotEmpty(ContentRegistry.CookRecipes);
        Assert.All(ContentRegistry.CookRecipes, cook =>
        {
            var bake = ContentRegistry.BakeRecipeForInput(cook.InputId);
            Assert.NotNull(bake);
            Assert.Equal((cook.ResultId, cook.ResultCount), (bake.ResultId, bake.ResultCount));
            Assert.True(bake.CookSeconds <= cook.CookSeconds);
        });
    }

    [Fact]
    public void TheFurnaceAndBloomeryShellsAreMadeOfABakedMaterial()
    {
        var baked = ContentRegistry.BakeRecipes.Select(r => r.ResultId).ToHashSet();
        var shells = BlockType.Types.Values
            .Where(t => t.Bloomery != null || t.Kiln is { CanAlloy: true })
            .Select(t => t.CubeSource()).ToList();
        Assert.NotEmpty(shells);
        foreach (var shell in shells)
        {
            var recipes = ContentRegistry.Recipes.Where(r => r.ResultId == shell).ToList();
            Assert.NotEmpty(recipes);
            Assert.All(recipes, r => Assert.Contains(r.Ingredients, i => i.AcceptedIds.Any(baked.Contains)));
        }
    }
}
