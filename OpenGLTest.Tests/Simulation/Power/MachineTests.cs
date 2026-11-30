using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>
/// The powered machines (plans/TODO.md P-21): a crusher or a sawmill works its input only while its network turns and
/// throws out its recipe's result and byproducts; it takes only an input it has a recipe for, never a second kind on top of
/// the first, and stops at its cap; a mechanical bellows strokes only while turning; a machine whose block is gone drops
/// what it held; and what a machine holds survives a save.
/// </summary>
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
        Assert.Equal(recipe.ResultCount, drops.Drops.Count(d => d.BlockId == recipe.ResultId));
        Assert.Equal(0, chest.CountOf(needs[0].AcceptedIds[0]));
    }

    [Fact]
    public void WashingYieldsMoreOfTheMetalAndATraceOfAnother()
    {
        Assert.NotEmpty(ContentRegistry.WashRecipes);
        foreach (var recipe in ContentRegistry.WashRecipes)
        {
            var crushed = ContentRegistry.MeltRecipeForInput(recipe.InputId)!;
            var washed = ContentRegistry.MeltRecipeForInput(recipe.ResultId)!;
            Assert.Equal(crushed.MaterialId, washed.MaterialId);
            Assert.True(washed.AmountMl > crushed.AmountMl, $"{recipe.Name}: washing gains no metal");
            var (trace, _) = Assert.Single(recipe.Byproducts);
            Assert.NotEqual(crushed.MaterialId, ContentRegistry.MeltRecipeForInput(trace)!.MaterialId);
        }
    }

    [Fact]
    public void AnOreWasherWorksOnlyWhileWaterReachesItByACellOrAPipe()
    {
        var (manager, chunk) = PoweredMachine("ore_washer");
        var power = new PowerManager();
        var fluidPipes = new FluidPipeManager();
        var machines = new MachineManager(cell => fluidPipes.SuppliesWater(manager, cell));
        var drops = new DropManager();
        var recipe = ContentRegistry.WashRecipes[0];
        Assert.Equal(1, machines.TryInsert(MachineCell, MachineKind.Wash, recipe.InputId, 1));
        void Run()
        {
            for (var i = 0; i < 200 && drops.Drops.Count == 0; i++)
            {
                if (i % 10 == 0) TurnCranks(power, manager);
                power.Update(0.1f, manager, authoritative: true);
                machines.Update(0.1f, manager, power, drops, Chests, new PipeManager(), NoPump);
            }
        }

        // Dry, it turns but washes nothing
        Run();
        Assert.Empty(drops.Drops);

        // A fluid pipe against it into a water source waters it once its far end pulls
        var water = ContentRegistry.RequireBlock("water").Id;
        chunk.SetBlockRaw(4, 2, 3, ContentRegistry.RequireBlock("fluid_pipe").Id, 0);
        chunk.SetBlockRaw(4, 2, 4, water, VoxelEngine.Simulation.Fluids.FluidState.Source);
        Assert.False(machines.Watered(MachineCell, manager));
        const int south = 1;
        fluidPipes.Ports.Set((4, 2, 3), south, SideRole.Input);
        Assert.True(machines.Watered(MachineCell, manager));
        Run();
        Assert.Contains(drops.Drops, d => d.BlockId == recipe.ResultId);
        Assert.Contains(drops.Drops, d => d.BlockId == recipe.Byproducts[0].Id);
    }

    private static readonly ChestManager Chests = new();

    private static bool NoPump((int X, int Y, int Z) cell, float fall) => false;

    // An input the machine has a recipe for
    private static ushort InputOf(string machine) =>
        machine == "crusher" ? ContentRegistry.CrushRecipes[0].InputId : ContentRegistry.SawRecipes[0].InputId;

    [Theory]
    [InlineData("crusher")]
    [InlineData("sawmill")]
    public void AMachineWorksOnlyWhileItsNetworkTurnsAndThrowsOutItsRecipe(string machine)
    {
        var (manager, _) = PoweredMachine(machine);
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var kind = MachineManager.KindAt(manager, MachineCell);
        var input = InputOf(machine);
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
        var recipe = machines.RecipeFor(MachineCell, kind, input)!;
        var ids = drops.Drops.Select(d => d.BlockId).ToList();
        Assert.Equal(recipe.ResultCount, ids.Count(id => id == recipe.ResultId));
        foreach (var (id, count) in recipe.Byproducts)
            Assert.Equal(count, ids.Count(d => d == id));
        Assert.Equal(1, machines.StateAt(MachineCell)!.Count);
    }

    [Fact]
    public void TheLookAtBarShowsWhatAMachineHoldsAndFillsWhileItWorks()
    {
        var (manager, _) = PoweredMachine("crusher");
        var power = new PowerManager();
        var machines = new MachineManager();
        var seconds = BlockType.ById[ContentRegistry.RequireBlock("crusher").Id]!.Power!.Seconds;
        Assert.Null(StationBars.Machine(machines.StateAt(MachineCell), seconds, 1f));

        var input = InputOf("crusher");
        machines.TryInsert(MachineCell, MachineKind.Crush, input, 3);
        var before = Assert.Single(StationBars.Machine(machines.StateAt(MachineCell), seconds, 1f)!);
        var detail = StationBars.MachineDetail(MachineKind.Crush, 1f, machines.StateAt(MachineCell));
        Assert.Contains(Inventory.DisplayName(input), detail);
        Assert.Contains("3", detail);

        TurnCranks(power, manager);
        power.Update(0.1f, manager, authoritative: true);
        machines.Update(0.1f, manager, power, new DropManager(), Chests, new PipeManager(), NoPump);
        var after = Assert.Single(StationBars.Machine(machines.StateAt(MachineCell), seconds, power.SpeedAt(MachineCell))!);
        Assert.True(after.Fraction > before.Fraction, "the bar did not fill while the crusher worked");
        Assert.InRange(after.Fraction, 0f, 1f);
    }

    [Fact]
    public void AMachineTakesOnlyItsOwnInputsOneKindAtATimeUpToItsCap()
    {
        var machines = new MachineManager();
        var crushable = InputOf("crusher");
        var sawable = InputOf("sawmill");
        Assert.Equal(0, machines.TryInsert(MachineCell, MachineKind.Crush, sawable, 1));
        Assert.Equal(0, machines.TryInsert(MachineCell, MachineKind.Bellows, crushable, 1));

        Assert.Equal(1, machines.TryInsert(MachineCell, MachineKind.Crush, crushable, 1));
        var other = ContentRegistry.CrushRecipes.First(r => r.InputId != crushable).InputId;
        Assert.Equal(0, machines.TryInsert(MachineCell, MachineKind.Crush, other, 1));

        var taken = machines.TryInsert(MachineCell, MachineKind.Crush, crushable, MachineConfig.InputCap * 2);
        Assert.Equal(MachineConfig.InputCap, 1 + taken);
        Assert.Equal(0, machines.TryInsert(MachineCell, MachineKind.Crush, crushable, 1));

        Assert.True(machines.TryTake(MachineCell, out var id, out var count));
        Assert.Equal((crushable, MachineConfig.InputCap), (id, count));
        Assert.False(machines.TryTake(MachineCell, out _, out _));
    }

    [Fact]
    public void AMechanicalBellowsStrokesItsCellOnlyWhileTurning()
    {
        var (manager, _) = PoweredMachine("mechanical_bellows");
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var strokes = new List<(int X, int Y, int Z)>();
        bool Pump((int X, int Y, int Z) cell, float fall)
        {
            Assert.True(fall >= 0f);
            strokes.Add(cell);
            return true;
        }

        for (var i = 0; i < 50; i++)
        {
            power.Update(0.1f, manager, authoritative: true);
            machines.Update(0.1f, manager, power, drops, Chests, new PipeManager(), Pump);
        }
        Assert.Empty(strokes);

        TurnCranks(power, manager);
        for (var i = 0; i < 30; i++)
        {
            power.Update(0.1f, manager, authoritative: true);
            machines.Update(0.1f, manager, power, drops, Chests, new PipeManager(), Pump);
        }
        Assert.NotEmpty(strokes);
        Assert.All(strokes, cell => Assert.Equal(MachineCell, cell));
    }

    [Fact]
    public void AMachineWhoseBlockIsGoneDropsWhatItHeld()
    {
        var (manager, chunk) = PoweredMachine("crusher");
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var input = InputOf("crusher");
        machines.TryInsert(MachineCell, MachineKind.Crush, input, 3);

        chunk.SetBlockRaw(MachineCell.X, MachineCell.Y, MachineCell.Z, 0, 0);
        machines.Update(0.1f, manager, power, drops, Chests, new PipeManager(), NoPump);
        Assert.Equal(3, drops.Drops.Count(d => d.BlockId == input));
        Assert.Null(machines.StateAt(MachineCell));
    }

    [Fact]
    public void WhatAMachineHoldsSurvivesASave()
    {
        var machines = new MachineManager();
        var input = InputOf("sawmill");
        machines.TryInsert(MachineCell, MachineKind.Saw, input, 5);

        var restored = new MachineManager();
        Assert.Equal(0, restored.Restore(machines.Capture()));
        var state = restored.StateAt(MachineCell)!;
        Assert.Equal((input, 5), (state.InputId, state.Count));
    }
}
