using System;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>
/// A crush recipe of several ingredients (black powder's mix) in a powered crusher: each part sits in a stack of its own,
/// a unit is stamped only once every part is in and spends each by its count, a part missing waits without jamming the
/// others (by hand, from chests), the look-at line names what is missing, nothing outside the mix joins it, what it holds
/// survives a save, and the quern and the hammer's blow never work a machine-only recipe (the quern says why).
/// </summary>
public sealed class MachineMixTests
{
    public MachineMixTests() => TestContent.EnsureLoaded();

    private const byte AlongX = 2;
    private static readonly (int X, int Y, int Z) Mill = (4, 2, 2);

    private static MachineRecipe Mix =>
        MachineRecipes.For(MachineKind.Crush).First(r => r.Mix is { Count: > 1 });

    private static readonly Func<(int X, int Y, int Z), float, bool> NoPump = (_, _) => false;

    // A stamp mill on the end of a west-east shaft, behind a row of hand cranks that carry its draw
    private static (ChunkManager Manager, Chunk Chunk) PoweredMill()
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        var crank = ContentRegistry.RequireBlock("hand_crank");
        var mill = ContentRegistry.RequireBlock("stamp_mill");
        Assert.Equal(MachineKind.Crush, mill.Power!.Machine);
        var cranks = (int)MathF.Ceiling(mill.Power.Draw / crank.Power!.Capacity);
        for (var i = 0; i < cranks; i++) chunk.SetBlockRaw(2 - i, 2, 2, crank.Id, AlongX);
        chunk.SetBlockRaw(3, 2, 2, ContentRegistry.RequireBlock("shaft").Id, AlongX);
        chunk.SetBlockRaw(Mill.X, Mill.Y, Mill.Z, mill.Id, AlongX);
        return (manager, chunk);
    }

    private static void Run(ChunkManager manager, PowerManager power, MachineManager machines, DropManager drops,
        ChestManager chests, float seconds)
    {
        for (var i = 0; i * 0.1f < seconds; i++)
        {
            if (i % 10 == 0)
                for (var x = 2; power.Crank(manager, (x, 2, 2)); x--) { }
            power.Update(0.1f, manager, authoritative: true);
            machines.Update(0.1f, manager, power, drops, chests, new PipeManager(), NoPump);
        }
    }

    private static string Detail(MachineManager machines)
    {
        var state = machines.StateAt(Mill);
        var recipe = state == null ? null : machines.RecipeFor(Mill, MachineKind.Crush, state);
        return StationBars.MachineDetail(MachineKind.Crush, 1f, state, null, null,
            recipe == null || state == null ? null : MachineManager.Missing(recipe, state));
    }

    [Fact]
    public void AMixIsStampedOnlyOnceEveryPartIsInAndEachUnitSpendsEveryPartByItsCount()
    {
        var (manager, _) = PoweredMill();
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var mix = Mix;
        var parts = mix.Mix!;
        var (lastId, lastCount) = parts[^1];

        // Every part but the last, two units' worth: it turns, stamps nothing and says what it still needs
        foreach (var (id, count) in parts.Take(parts.Count - 1))
            Assert.Equal(count * 2, machines.TryInsert(Mill, MachineKind.Crush, id, count * 2));
        Run(manager, power, machines, drops, new ChestManager(), 20f);
        Assert.DoesNotContain(drops.Drops, d => d.BlockId == mix.ResultId);
        var waiting = Detail(machines);
        Assert.Contains("needs", waiting);
        Assert.Contains(Inventory.DisplayName(lastId), waiting);

        // The last part, one unit's worth: one unit is stamped, every part spent by its count
        Assert.Equal(lastCount, machines.TryInsert(Mill, MachineKind.Crush, lastId, lastCount));
        Run(manager, power, machines, drops, new ChestManager(), 20f);
        Assert.Equal(mix.ResultCount, drops.Drops.Count(d => d.BlockId == mix.ResultId));
        var state = machines.StateAt(Mill)!;
        foreach (var (id, count) in parts.Take(parts.Count - 1))
            Assert.Equal(count, state.CountOf(id));
        Assert.Equal(0, state.CountOf(lastId));
        Assert.Contains(Inventory.DisplayName(lastId), Detail(machines));
    }

    [Fact]
    public void NothingOutsideTheMixJoinsItAndNoPartJoinsAPlainInput()
    {
        var machines = new MachineManager();
        var (first, _) = Mix.Mix![0];
        var plain = ContentRegistry.CrushRecipes.First(r => !r.MachineOnly).InputId;

        Assert.Equal(1, machines.TryInsert(Mill, MachineKind.Crush, first, 1));
        Assert.False(machines.Takes(Mill, MachineKind.Crush, plain));
        Assert.Equal(0, machines.TryInsert(Mill, MachineKind.Crush, plain, 1));
        // Each part has a stack and a cap of its own
        Assert.Equal(MachineConfig.InputCap - 1, machines.TryInsert(Mill, MachineKind.Crush, first, MachineConfig.InputCap * 2));
        foreach (var (id, _) in Mix.Mix!.Skip(1))
            Assert.Equal(MachineConfig.InputCap, machines.TryInsert(Mill, MachineKind.Crush, id, MachineConfig.InputCap * 2));

        // Taken back, every stack comes out
        Assert.True(machines.TryTake(Mill, out var held));
        Assert.Equal(Mix.Mix!.Select(p => p.Id).Order(), held.Select(h => h.Id).Order());

        // A plain input in the mill keeps every part out
        Assert.Equal(1, machines.TryInsert(Mill, MachineKind.Crush, plain, 1));
        foreach (var (id, _) in Mix.Mix!)
            Assert.Equal(0, machines.TryInsert(Mill, MachineKind.Crush, id, 1));
    }

    [Fact]
    public void AMillPullsTheMissingPartFromItsChestWhileAFullPartWaitsAndNeverPullsAStranger()
    {
        var (manager, chunk) = PoweredMill();
        var chests = new ChestManager();
        // A chest on top: the side a machine pulls from by default
        chunk.SetBlockRaw(Mill.X, Mill.Y + 1, Mill.Z, ContentRegistry.RequireBlock("wooden_chest").Id, 0);
        var chest = chests.Open(manager, Mill.X, Mill.Y + 1, Mill.Z)!;
        var power = new PowerManager();
        var machines = new MachineManager();
        var drops = new DropManager();
        var mix = Mix;
        var parts = mix.Mix!;
        var plain = ContentRegistry.CrushRecipes.First(r => !r.MachineOnly && ItemRegistry.IsItem(r.InputId)).InputId;

        // A full stack of the first part already in, a stranger in the chest's first slot and every other part but the
        // last behind it: the mill skips the stranger and the full part and pulls the rest
        Assert.Equal(MachineConfig.InputCap, machines.TryInsert(Mill, MachineKind.Crush, parts[0].Id, MachineConfig.InputCap));
        ChestTransfer.Place(chest, plain, 8);
        ChestTransfer.Place(chest, parts[0].Id, 8);
        foreach (var (id, count) in parts.Skip(1).Take(parts.Count - 2))
            ChestTransfer.Place(chest, id, count * 4);
        Run(manager, power, machines, drops, chests, 5f);
        Assert.Equal(8, chest.CountOf(plain));
        Assert.DoesNotContain(drops.Drops, d => d.BlockId == mix.ResultId);
        foreach (var (id, count) in parts.Skip(1).Take(parts.Count - 2))
            Assert.Equal(count * 4, machines.StateAt(Mill)!.CountOf(id));

        // The missing part arrives in the chest: the mill pulls it and stamps
        ChestTransfer.Place(chest, parts[^1].Id, parts[^1].Count * 2);
        Run(manager, power, machines, drops, chests, 20f);
        Assert.Contains(drops.Drops, d => d.BlockId == mix.ResultId);
        Assert.Equal(8, chest.CountOf(plain));
    }

    [Fact]
    public void AMixSurvivesASave()
    {
        var machines = new MachineManager();
        foreach (var (id, count) in Mix.Mix!)
            machines.TryInsert(Mill, MachineKind.Crush, id, count + 1);

        var restored = new MachineManager();
        Assert.Equal(0, restored.Restore(machines.Capture()));
        var state = restored.StateAt(Mill)!;
        foreach (var (id, count) in Mix.Mix!)
            Assert.Equal(count + 1, state.CountOf(id));
    }

    [Fact]
    public void NoQuernOrHammerWorksAMachineOnlyRecipeAndTheQuernSaysWhy()
    {
        var machineOnly = ContentRegistry.CrushRecipes.Where(r => r.MachineOnly).ToList();
        Assert.NotEmpty(machineOnly);
        var querns = new QuernManager();
        foreach (var recipe in machineOnly)
        foreach (var (id, _) in recipe.Ingredients)
        {
            Assert.NotSame(recipe, ContentRegistry.CrushRecipeForInput(id));
            Assert.True(ContentRegistry.IsMachineCrushIngredient(id));
            if (ContentRegistry.CrushRecipeForInput(id) != null) continue;
            Assert.False(querns.TryInsert(0, 0, 0, id));
            Assert.Contains(Inventory.DisplayName(recipe.ResultId), BlockInteractions.QuernRefusal(id));
        }
        // Every mix of several parts is machine-only: a quern grinds one thing at a time
        Assert.All(ContentRegistry.CrushRecipes.Where(r => r.Ingredients.Count > 1), r => Assert.True(r.MachineOnly, r.Name));
    }
}
