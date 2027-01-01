using System;
using System.Linq;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>The powered machines (plans/TODO.md P-21).</summary>
public sealed class MachineTests
{
    public MachineTests() => TestContent.EnsureLoaded();

    private const byte AlongX = 2;

    // A machine on the end of a west-east shaft, driven by a row of hand cranks behind it: as many as its draw needs
    private static (ChunkManager Manager, Chunk Chunk) PoweredMachine(string machine)
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        var crank = ContentRegistry.RequireBlock("hand_crank");
        var cranks = (int)MathF.Ceiling(ContentRegistry.RequireBlock(machine).Power!.Draw / crank.Power!.Capacity);
        for (var i = 0; i < cranks; i++) chunk.SetBlockRaw(2 - i, 2, 2, crank.Id, AlongX);
        chunk.SetBlockRaw(3, 2, 2, ContentRegistry.RequireBlock("shaft").Id, AlongX);
        chunk.SetBlockRaw(4, 2, 2, ContentRegistry.RequireBlock(machine).Id, AlongX);
        return (manager, chunk);
    }

    // Turns every crank of the row PoweredMachine laid
    private static void TurnCranks(PowerManager power, ChunkManager manager)
    {
        for (var x = 2; power.Crank(manager, (x, 2, 2)); x--) { }
    }

    private static readonly (int X, int Y, int Z) MachineCell = (4, 2, 2);

    [Fact]
    public void AnAssemblerCraftsItsPickedRecipeOnlyOnceTheChestsOnItsPullingSidesHoldEveryIngredient()
    {
        var (manager, chunk) = PoweredMachine("assembler");
        var chests = new ChestManager();
        // A chest on top: the side an assembler pulls from by default
        chunk.SetBlockRaw(4, 3, 2, ContentRegistry.RequireBlock("wooden_chest").Id, 0);
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var recipes = MachineRecipes.For(MachineKind.Assemble);
        var pick = recipes.ToList().FindIndex(r => r.Ingredients!.Count > 1);
        Assert.True(pick >= 0, "no workbench recipe takes two ingredients");
        var recipe = recipes[pick];
        Assert.True(machines.Pick(MachineCell, MachineKind.Assemble, pick));
        var chest = chests.Open(manager, 4, 3, 2)!;
        void Run()
        {
            for (var i = 0; i < 120; i++)
            {
                if (i % 10 == 0) TurnCranks(power, manager);
                power.Update(0.1f, manager, authoritative: true);
                machines.Update(0.1f, manager, power, drops, chests, new PipeManager(), NoPump);
            }
        }

        // Every ingredient but the last: nothing is crafted and nothing taken
        var needs = recipe.Ingredients!;
        foreach (var need in needs.Take(needs.Count - 1))
            ChestTransfer.Place(chest, need.AcceptedIds[0], need.Count);
        Run();
        Assert.DoesNotContain(drops.Drops, d => d.BlockId == recipe.ResultId);
        Assert.Equal(needs[0].Count, chest.CountOf(needs[0].AcceptedIds[0]));

        // The last one in: one craft takes them all and pushes the result out
        ChestTransfer.Place(chest, needs[^1].AcceptedIds[0], needs[^1].Count);
        Run();
        Assert.Equal(recipe.ResultCount, drops.Drops.CountOf(recipe.ResultId));
        Assert.Equal(0, chest.CountOf(needs[0].AcceptedIds[0]));
    }

    private static readonly ChestManager Chests = new();

    private static bool NoPump((int X, int Y, int Z) cell, float fall) => false;

    // An input the sawmill has a recipe for
    private static ushort SawInput => ContentRegistry.SawRecipes[0].InputId;

    [Fact]
    public void AMachineWorksOnlyWhileItsNetworkTurnsAndThrowsOutItsRecipe()
    {
        var (manager, _) = PoweredMachine("sawmill");
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var kind = MachineManager.KindAt(manager, MachineCell);
        var input = SawInput;
        Assert.Equal(2, machines.TryInsert(MachineCell, kind, input, 2));

        // Still: nothing happens however long it waits
        for (var i = 0; i < 100; i++)
        {
            power.Update(0.1f, manager, authoritative: true);
            machines.Update(0.1f, manager, power, drops, Chests, new PipeManager(), NoPump);
        }
        Assert.Empty(drops.Drops);
        Assert.Equal(2, machines.StateAt(MachineCell)!.Count);

        // Turned: the first unit comes out as its recipe, and only one unit is spent for it
        for (var i = 0; i < 200 && drops.Drops.Count == 0; i++)
        {
            if (i % 10 == 0) TurnCranks(power, manager);
            power.Update(0.1f, manager, authoritative: true);
            machines.Update(0.1f, manager, power, drops, Chests, new PipeManager(), NoPump);
        }
        var recipe = MachineRecipes.Resolve(kind, machines.PickAt(MachineCell, kind), input)!;
        var ids = drops.Drops.ItemIds().ToList();
        Assert.Equal(recipe.ResultCount, ids.Count(id => id == recipe.ResultId));
        foreach (var (id, count) in recipe.Byproducts)
            Assert.Equal(count, ids.Count(d => d == id));
        Assert.Equal(1, machines.StateAt(MachineCell)!.Count);
    }

    [Fact]
    public void AMachineWhoseBlockIsGoneDropsWhatItHeld()
    {
        var (manager, chunk) = PoweredMachine("sawmill");
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var input = SawInput;
        machines.TryInsert(MachineCell, MachineKind.Saw, input, 3);

        chunk.SetBlockRaw(MachineCell.X, MachineCell.Y, MachineCell.Z, 0, 0);
        machines.Update(0.1f, manager, power, drops, Chests, new PipeManager(), NoPump);
        Assert.Equal(3, drops.Drops.CountOf(input));
        Assert.Null(machines.StateAt(MachineCell));
    }

    [Fact]
    public void WhatAMachineHoldsSurvivesASave()
    {
        var machines = new MachineManager();
        var input = SawInput;
        machines.TryInsert(MachineCell, MachineKind.Saw, input, 5);

        var restored = new MachineManager();
        Assert.Equal(0, restored.Restore(machines.Capture()));
        var state = restored.StateAt(MachineCell)!;
        Assert.Equal((input, 5), (state.InputId, state.Count));
    }
}
