using System;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>
/// The machines' recipe lists and picks (plans/TODO.md P-21): the sawmill works all woodworking (its own recipes and every
/// one-ingredient recipe of a workbench with a saw, each input once per result); the assembler works no recipe that needs a
/// station upgrade, so no machine is an ungated way to one; auto works an input by the machine's own recipe
/// first; a picked recipe is the only one a machine takes, worked its input count a unit; and the picks ride the station
/// snapshot, the save and the wrench's intent unchanged.
/// </summary>
public sealed class MachineRecipeTests
{
    public MachineRecipeTests() => TestContent.EnsureLoaded();

    private static readonly (int X, int Y, int Z) Cell = (4, 2, 2);

    [Fact]
    public void TheSawmillWorksEveryInputASawBenchCutsAloneIntoTheSameResultOnce()
    {
        var sawmill = MachineRecipes.For(MachineKind.Saw);
        var atTheBench = ContentRegistry.Recipes
            .Where(r => r.Upgrade?.Name == "saw" && r.Ingredients.Length == 1).ToList();
        Assert.NotEmpty(atTheBench);
        foreach (var recipe in atTheBench)
        foreach (var input in recipe.Ingredients[0].AcceptedIds)
            Assert.Single(sawmill, r => r.ResultId == recipe.ResultId && r.Accepts(input));
    }

    [Fact]
    public void NoMachineIsAnUngatedWayToARecipeThatNeedsAnUpgrade()
    {
        // The assembler holds a plain workbench: every recipe it works needs no upgrade
        var gated = ContentRegistry.Recipes.Where(r => r.NeedsUpgrade).Select(r => r.Name).ToHashSet();
        Assert.NotEmpty(gated);
        Assert.DoesNotContain(MachineRecipes.For(MachineKind.Assemble), r => gated.Contains(r.Name));

        // The sawmill takes only the saw's own recipes and its machine folder's, never another upgrade's
        var sawn = ContentRegistry.Recipes.Where(r => r.NeedsUpgrade && r.Upgrade!.Name != "saw").Select(r => r.Name);
        Assert.DoesNotContain(MachineRecipes.For(MachineKind.Saw), r => sawn.Contains(r.Name));
    }

    [Fact]
    public void OnAutoAMachineWorksAnInputByItsOwnRecipeFirst()
    {
        foreach (var own in ContentRegistry.SawRecipes)
            Assert.Equal(own.Name, MachineRecipes.Resolve(MachineKind.Saw, MachineRecipes.Auto, own.InputId)!.Name);
    }

    // A sawmill on the end of a water wheel standing in water, which carries its draw
    private static (ChunkManager Manager, PowerManager Power) Sawmill()
    {
        var (manager, chunk) = MeshTestWorld.WalledArea();
        chunk.SetBlockRaw(Cell.X, Cell.Y, Cell.Z, ContentRegistry.RequireBlock("sawmill").Id, 2);
        chunk.SetBlockRaw(Cell.X - 1, Cell.Y, Cell.Z, ContentRegistry.RequireBlock("water_wheel").Id, 2);
        chunk.SetBlockRaw(Cell.X - 1, Cell.Y - 1, Cell.Z, ContentRegistry.RequireBlock("water").Id, 0);
        var power = new PowerManager();
        power.Update(PowerConfig.SweepSeconds, manager, authoritative: true);
        return (manager, power);
    }

    [Fact]
    public void APickedRecipeIsTheOnlyOneTheMachineTakesAndItWorksItsInputCountAUnit()
    {
        var recipes = MachineRecipes.For(MachineKind.Saw);
        var pick = recipes.ToList().FindIndex(r => r.InputCount > 1);
        Assert.True(pick >= 0, "no sawmill recipe takes more than one input a unit");
        var recipe = recipes[pick];
        var (manager, power) = Sawmill();
        Assert.True(power.SpeedAt(Cell) > 0f, "the test sawmill never turned");
        var machines = new MachineManager();
        Assert.True(machines.Pick(Cell, MachineKind.Saw, pick));
        Assert.False(machines.Pick(Cell, MachineKind.Saw, recipes.Count));

        // Anything the picked recipe does not take is refused, even what auto would saw
        var other = ContentRegistry.SawRecipes.First(r => !recipe.Accepts(r.InputId)).InputId;
        Assert.Equal(0, machines.TryInsert(Cell, MachineKind.Saw, other, 1));

        // One short of a unit waits however long it turns
        var drops = new DropManager();
        void Run(float seconds)
        {
            for (var t = 0f; t < seconds; t += 0.1f)
            {
                power.Update(0.1f, manager, authoritative: true);
                machines.Update(0.1f, manager, power, drops, new ChestManager(), new PipeManager(), (_, _) => false);
            }
        }
        var input = recipe.InputIds[0];
        Assert.Equal(recipe.InputCount - 1, machines.TryInsert(Cell, MachineKind.Saw, input, recipe.InputCount - 1));
        Run(ContentRegistry.RequireBlock("sawmill").Power!.Seconds * 3f);
        Assert.Empty(drops.Drops);

        // The last one makes a unit: the whole input count is spent for one result
        Assert.Equal(1, machines.TryInsert(Cell, MachineKind.Saw, input, 1));
        Run(ContentRegistry.RequireBlock("sawmill").Power!.Seconds * 3f);
        Assert.Equal(recipe.ResultCount, drops.Drops.Count(d => d.BlockId == recipe.ResultId));
        Assert.Null(machines.StateAt(Cell));
    }

    [Fact]
    public void PicksRideTheSnapshotTheSaveAndTheIntentUnchanged()
    {
        var pick = MachineRecipes.For(MachineKind.Saw).Count - 1;
        var server = new MachineManager();
        Assert.True(server.Pick(Cell, MachineKind.Saw, pick));

        using var writer = new PacketWriter(NetMessage.StationState);
        server.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        var client = new MachineManager();
        client.ReadNet(reader);
        Assert.Equal(pick, client.PickAt(Cell, MachineKind.Saw));
        // A pick is its machine kind's: another kind at the cell reads auto
        Assert.Equal(MachineRecipes.Auto, client.PickAt(Cell, MachineKind.Crush));

        var restored = new MachineManager();
        Assert.Equal(0, restored.RestorePicks(server.CapturePicks()));
        Assert.Equal(pick, restored.PickAt(Cell, MachineKind.Saw));

        var intent = WorldIntent.PickRecipe(Vector3.Zero, Vector3.UnitX, new Vector3(Cell.X, Cell.Y, Cell.Z), pick);
        using var intentWriter = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(intentWriter, 7, intent);
        using var intentReader = new PacketReader(intentWriter.ToArray());
        Assert.Equal(NetMessage.WorldIntent, intentReader.Message);
        var read = WorldIntentCodec.Read(intentReader, out var seq);
        Assert.Equal(7, seq);
        Assert.Equal((NetIntentKind.PickRecipe, Cell, pick), (read.Kind, (read.X, read.Y, read.Z), read.Slot));
    }

    [Fact]
    public void APickIntentPastAnyListIsAMalformedFrame()
    {
        var bad = WorldIntent.PickRecipe(Vector3.Zero, Vector3.UnitX, Vector3.Zero, WorldIntentCodec.MaxRecipePick + 1);
        using var writer = new PacketWriter(NetMessage.WorldIntent);
        WorldIntentCodec.Write(writer, 1, bad);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.WorldIntent, reader.Message);
        Assert.Throws<InvalidDataException>(() => WorldIntentCodec.Read(reader, out _));
    }
}
