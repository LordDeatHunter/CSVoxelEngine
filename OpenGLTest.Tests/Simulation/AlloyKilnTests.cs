using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The kiln's vessel rules over the shipped content: a plain kiln's crucible refuses a second metal; the alloy furnace
/// is a smeltery (its own vessel, no crucible) that takes any metal in any order, melts it all, turns the full sets
/// into their alloy and leaves the rest as it is, without gaining or losing a milliliter; and a faucet pours its
/// picked metal into a mold until the mold is full or the metal runs out.
/// </summary>
public sealed class AlloyKilnTests
{
    public AlloyKilnTests() => TestContent.EnsureLoaded();

    private static BlockType Kiln => ContentRegistry.RequireBlock("mud_brick_kiln");
    private static BlockType Smeltery => BlockType.Types.Values.First(t => t.Kiln is { IsVessel: true });
    private static Item Crucible => ContentRegistry.RequireItem("crucible");
    private static byte Material(string name) => ContentRegistry.MoltenMaterialByName(name)!.Id;
    private static AlloyRecipe Bronze => ContentRegistry.AlloyRecipes.Single(a => a.ResultId == Material("bronze"));

    private static MeltRecipe MeltOf(string itemName) =>
        ContentRegistry.MeltRecipeForInput(ContentRegistry.RequireItem(itemName).Id)!;

    private static (ChunkManager Manager, KilnManager Kilns, DropManager Drops, KilnManager.KilnState State) Built(
        BlockType type, Vector3 anchor)
    {
        var (manager, _) = MeshTestWorld.WalledArea();
        Multiblock.Convert(manager, anchor, 0, type, new HashSet<Vector3>());
        var kilns = new KilnManager();
        kilns.Ensure(anchor, 0, type.Id);
        return (manager, kilns, new DropManager(), kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!);
    }

    private static Item FuelFor(KilnManager.KilnState state) =>
        ItemRegistry.All.Where(i => i.FuelSeconds > 0f
                && (state.Profile.FuelTag == null || ContentRegistry.IsInTag(state.Profile.FuelTag, i.Id)))
            .MaxBy(i => i.FuelSeconds)!;

    // Charges one melt input after another until the vessel holds `ml` of its metal
    private static void Charge(KilnManager kilns, Vector3 anchor, KilnManager.KilnState state, MeltRecipe input, int ml)
    {
        while (state.Contents.PendingOf(input.MaterialId) + state.Contents.MoltenOf(input.MaterialId) < ml)
            Assert.True(kilns.TryInsertMelt(anchor, input.InputId));
    }

    // Burns until nothing is left to melt, checking every step that no milliliter appears or vanishes
    private static void BurnDown(KilnManager kilns, Vector3 anchor, ChunkManager manager, DropManager drops,
        KilnManager.KilnState state)
    {
        var fuel = FuelFor(state);
        if (!state.Lit)
        {
            while (kilns.TryAddFuel(anchor, fuel)) { }
            Assert.True(kilns.Ignite(anchor));
        }
        var total = state.Contents.TotalMl;
        var dt = state.Profile.MeltSeconds / 4f;
        for (var seconds = 0f; KilnManager.MeltingMaterial(state) != 0 || seconds == 0f; seconds += dt)
        {
            Assert.True(seconds < fuel.FuelSeconds * state.Profile.FuelCap, "the charge never finished melting");
            kilns.Update(dt, manager, drops);
            Assert.Equal(total, state.Contents.TotalMl);
        }
    }

    [Fact]
    public void APlainKilnRefusesASecondMetalAndKeepsWhatItHas()
    {
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, _, state) = Built(Kiln, anchor);
        Assert.True(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        Assert.True(kilns.TryInsertMelt(anchor, MeltOf("copper_ingot").InputId));
        var before = state.Contents;

        Assert.False(kilns.TryInsertMelt(anchor, MeltOf("tin_ingot").InputId));
        Assert.Equal(before, state.Contents);
    }

    [Fact]
    public void EveryMetalChargedInShowsInThePileAsItsOwnPieces()
    {
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, _, state) = Built(Smeltery, anchor);
        var inputs = new[] { MeltOf("crushed_copper"), MeltOf("crushed_lead"), MeltOf("crushed_tin") };
        foreach (var input in inputs)
            Assert.True(kilns.TryInsertMelt(anchor, input.InputId));

        // Not just the last one in: each metal's piece is an input that melts into that metal
        var pile = KilnManager.PendingPile(state);
        Assert.Equal(inputs.Length, pile.Count);
        Assert.Equal(inputs.Select(i => i.MaterialId).OrderBy(m => m),
            pile.Select(p => ContentRegistry.MeltRecipeForInput(p.ItemId)!.MaterialId).OrderBy(m => m));
        Assert.All(pile, p => Assert.Equal(1f, p.Scale));
    }

    [Fact]
    public void ASmelteryHoldsAFullSetOfEveryAlloyAndTakesNoCrucible()
    {
        var anchor = new Vector3(2, 2, 2);
        var (_, kilns, _, state) = Built(Smeltery, anchor);
        Assert.NotEmpty(ContentRegistry.AlloyRecipes);
        Assert.All(ContentRegistry.AlloyRecipes, alloy => Assert.True(alloy.SetMl <= state.Profile.VesselMl,
            $"{alloy.Name} needs {alloy.SetMl} ml, more than the smeltery holds"));
        Assert.False(kilns.TryPlaceCrucible(anchor, Crucible.Id, default));
        // Its own vessel takes a charge with no crucible in it
        Assert.True(kilns.TryInsertMelt(anchor, MeltOf("copper_ingot").InputId));
    }

    [Fact]
    public void ASmelteryMakesTheSameBronzeWhicheverMetalGoesInFirst()
    {
        var copper = MeltOf("copper_ingot");
        var tin = MeltOf("tin_ingot");
        var copperMl = Bronze.Parts.Single(p => p.MaterialId == copper.MaterialId).Ml;
        var tinMl = Bronze.Parts.Single(p => p.MaterialId == tin.MaterialId).Ml;

        var results = new List<CrucibleComponent>();
        foreach (var copperFirst in new[] { true, false })
        {
            var anchor = new Vector3(2, 2, 2);
            var (manager, kilns, drops, state) = Built(Smeltery, anchor);
            if (copperFirst)
            {
                Charge(kilns, anchor, state, copper, copperMl);
                Charge(kilns, anchor, state, tin, tinMl);
            }
            else
            {
                Charge(kilns, anchor, state, tin, tinMl);
                Charge(kilns, anchor, state, copper, copperMl);
            }
            var charged = state.Contents.TotalMl;
            BurnDown(kilns, anchor, manager, drops, state);

            // The whole set is molten bronze, exactly as much as went in
            Assert.Equal(charged, state.Contents.MoltenOf(Bronze.ResultId));
            Assert.Equal(0, state.Contents.PendingMl);
            results.Add(state.Contents with { PendingInputId = 0 });
        }
        Assert.Equal(results[0], results[1]);
    }

    [Fact]
    public void WhatMakesNoSetMeltsAndStaysAsItIs()
    {
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops, state) = Built(Smeltery, anchor);
        var copper = MeltOf("copper_ingot");
        var glass = ContentRegistry.MeltRecipeForInput(ContentRegistry.RequireBlock("sand").Id)!;
        Assert.DoesNotContain(ContentRegistry.AlloyRecipes, a => a.HasPart(glass.MaterialId) && a.HasPart(copper.MaterialId));
        Charge(kilns, anchor, state, copper, copper.AmountMl);
        Assert.True(kilns.TryInsertMelt(anchor, glass.InputId));

        BurnDown(kilns, anchor, manager, drops, state);
        Assert.Equal(copper.AmountMl, state.Contents.MoltenOf(copper.MaterialId));
        Assert.Equal(glass.AmountMl, state.Contents.MoltenOf(glass.MaterialId));
    }

    [Fact]
    public void AFaucetPoursThePickedMetalUntilTheMoldIsFullOrTheMetalRunsOut()
    {
        var anchor = new Vector3(2, 2, 2);
        var (manager, kilns, drops, state) = Built(Smeltery, anchor);
        var copper = MeltOf("copper_ingot");
        var glass = ContentRegistry.MeltRecipeForInput(ContentRegistry.RequireBlock("sand").Id)!;
        var recipe = ContentRegistry.CastRecipesList.First(r => r.MaterialId == copper.MaterialId && r.AmountMl > copper.AmountMl);
        Charge(kilns, anchor, state, copper, recipe.AmountMl + copper.AmountMl);
        Assert.True(kilns.TryInsertMelt(anchor, glass.InputId));
        BurnDown(kilns, anchor, manager, drops, state);

        // Only a molten metal may be picked, and the pick is what pours
        Assert.False(kilns.Select(anchor, Material("tin")));
        Assert.True(kilns.Select(anchor, copper.MaterialId));
        Assert.Equal(copper.MaterialId, KilnManager.PourMaterial(state));

        var mold = new Vector3(8, 2, 8);
        var chunk = manager.ChunkAt(8, 2, 8)!;
        var (lx, ly, lz) = VoxelCoords.LocalOf(8, 2, 8);
        chunk.SetBlockRaw(lx, ly, lz, recipe.MoldId, 0);
        var casting = new CastingManager();
        Assert.True(casting.TryStartFaucetPour(mold, recipe.MoldId, anchor, KilnManager.PourMaterial(state)));

        var before = state.Contents.MoltenOf(copper.MaterialId);
        var inventory = Inventory.Empty();
        for (var t = 0f; t < recipe.AmountMl / CastingManager.PourMlPerSecond + 2f; t += 0.1f)
            casting.Update(0.1f, manager, drops, new PlayerContext(inventory), 0f, kilns);

        var cast = casting.StateAt(8, 2, 8)!;
        Assert.False(cast.Pouring);
        Assert.Equal(recipe.AmountMl, cast.FilledMl);
        Assert.Equal(before - recipe.AmountMl, state.Contents.MoltenOf(copper.MaterialId));
        Assert.Equal(glass.AmountMl, state.Contents.MoltenOf(glass.MaterialId));

        // A second mold empties the rest and then pauses, keeping what it took
        var second = new Vector3(9, 2, 8);
        var (sx, sy, sz) = VoxelCoords.LocalOf(9, 2, 8);
        chunk.SetBlockRaw(sx, sy, sz, recipe.MoldId, 0);
        Assert.True(casting.TryStartFaucetPour(second, recipe.MoldId, anchor, copper.MaterialId));
        for (var t = 0f; t < recipe.AmountMl / CastingManager.PourMlPerSecond + 2f; t += 0.1f)
            casting.Update(0.1f, manager, drops, new PlayerContext(inventory), 0f, kilns);
        var partial = casting.StateAt(9, 2, 8)!;
        Assert.False(partial.Pouring);
        Assert.Equal(copper.AmountMl, partial.FilledMl);
        Assert.Equal(0, state.Contents.MoltenOf(copper.MaterialId));
    }
}
