using System;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>A crush recipe of several ingredients (black powder's mix) in a powered crusher.</summary>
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
        Assert.Equal(mix.ResultCount, drops.Drops.CountOf(mix.ResultId));
        var state = machines.StateAt(Mill)!;
        foreach (var (id, count) in parts.Take(parts.Count - 1))
            Assert.Equal(count, state.CountOf(id));
        Assert.Equal(0, state.CountOf(lastId));
        Assert.Contains(Inventory.DisplayName(lastId), Detail(machines));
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
}
