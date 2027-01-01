using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The stamp mill, a machine structure (plans/TODO.md P-21), in a live world: built from its frames and converted by
/// hand, a shaft's end against any of its cells drives the one machine its anchor is, an ore put in at a part cell is
/// worked there and thrown out over the structure; and a blast that takes a cell out reverts the rest to frames.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StampMillWorldTests : IDisposable
{
    private SupportTestWorld? _world;

    public StampMillWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose() => _world?.Dispose();

    private static BlockType Mill => ContentRegistry.RequireBlock("stamp_mill");

    private (int X, int Y, int Z) BuildMill()
    {
        _world = new SupportTestWorld();
        var anchor = new Vector3(2, _world.Top + 1, 2);
        _world.Load(8, _world.Top + 3, 6);
        foreach (var (dx, dy, dz) in CubeCells.Offsets(Mill.CubeSize()))
            _world.Set((int)anchor.X + dx, (int)anchor.Y + dy, (int)anchor.Z + dz, Mill.CubeSource());
        Assert.True(_world.World.Edits.TryConvertMultiblock(anchor + new Vector3(1, 1, Mill.CubeSize() - 1),
            Vector3.UnitZ, Mill, -Vector3.UnitZ));
        Assert.Equal(Mill.Id, _world.IdAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z));
        return ((int)anchor.X, (int)anchor.Y, (int)anchor.Z);
    }

    [Fact]
    public void AShaftAtAnyCellDrivesTheOneMachineItsAnchorIs()
    {
        var anchor = BuildMill();
        var world = _world!.World;
        // A west-east crank and shaft whose end meets the far upper part cell, not the anchor
        var part = (anchor.X + 1, anchor.Y + 1, anchor.Z + 1);
        const byte alongX = 2;
        _world.Set(part.Item1 + 1, part.Item2, part.Item3, ContentRegistry.RequireBlock("shaft").Id, alongX);
        TestWheels.Raise(_world.Set, (part.Item1 + 2, part.Item2, part.Item3), alongX, inWater: true);
        world.Stations.Power.Update(PowerConfig.SweepSeconds, _world.Manager, authoritative: true);
        world.Stations.Power.Update(0.05f, _world.Manager, authoritative: true);
        var machine = Assert.Single(world.Stations.Power.Machines());
        Assert.Equal(anchor, machine.Cell);
        Assert.Same(world.Stations.Power.NetworkAt(anchor), world.Stations.Power.NetworkAt(part));

        // Ore put in at the part cell is the anchor's, and it comes out over the structure
        Assert.Equal(anchor, MachineManager.AnchorOf(_world.Manager, part));
        var recipe = ContentRegistry.CrushRecipes[0];
        Assert.Equal(1, world.Stations.Machines.TryInsert(MachineManager.AnchorOf(_world.Manager, part), MachineKind.Crush,
            recipe.InputId, 1));
        for (var i = 0; i < 100 && world.Stations.Machines.StateAt(anchor) != null; i++)
        {
            world.Stations.Power.Update(0.1f, _world.Manager, authoritative: true);
            world.Stations.Machines.Update(0.1f, _world.Manager, world.Stations.Power, world.DropSpawner, world.Stations.Chests, world.Stations.Pipes, (_, _) => false);
        }
        var drop = Assert.Single(world.Drops, d => d.BlockId == recipe.ResultId);
        Assert.True(drop.Position.Y >= anchor.Y + Mill.CubeSize(), "the result came out inside the structure");
    }

    [Fact]
    public void ItsSidesReachAcrossTheWholeStructure()
    {
        var anchor = BuildMill();
        // Against the far part cells, where the anchor itself touches nothing
        var chest = ContentRegistry.RequireBlock("wooden_chest").Id;
        var size = Mill.CubeSize();
        var top = (anchor.X + size - 1, anchor.Y + size, anchor.Z + size - 1);
        var east = (anchor.X + size, anchor.Y, anchor.Z + size - 1);
        _world!.Set(top.Item1, top.Item2, top.Item3, chest);
        _world.Set(east.Item1, east.Item2, east.Item3, chest);
        var world = _world.World;
        const byte alongX = 2;
        _world.Set(anchor.X + size, anchor.Y + 1, anchor.Z, ContentRegistry.RequireBlock("shaft").Id, alongX);
        TestWheels.Raise(_world.Set, (anchor.X + size + 1, anchor.Y + 1, anchor.Z), alongX, inWater: true);
        var recipe = ContentRegistry.CrushRecipes[0];
        world.Stations.Chests.Open(_world.Manager, top.Item1, top.Item2, top.Item3)!.Set(0, new ChestSlot(recipe.InputId, recipe.Ingredients[0].Count, null));
        var output = world.Stations.Chests.Open(_world.Manager, east.Item1, east.Item2, east.Item3)!;
        for (var i = 0; i < 100 && output.CountOf(recipe.ResultId) == 0; i++)
        {
            world.Stations.Power.Update(0.1f, _world.Manager, authoritative: true);
            world.Stations.Machines.Update(0.1f, _world.Manager, world.Stations.Power, world.DropSpawner, world.Stations.Chests, world.Stations.Pipes, (_, _) => false);
        }
        Assert.Equal(recipe.ResultCount, output.CountOf(recipe.ResultId));
        Assert.Empty(world.Drops);
    }

    [Fact]
    public void ABlastThatTakesACellOutRevertsTheRestToFrames()
    {
        var anchor = BuildMill();
        // A raw clear, as a blast leaves it: no editor hook runs
        _world!.Set(anchor.X, anchor.Y, anchor.Z, 0);
        _world.World.Stations.MachineStructureSweep.Update(PowerConfig.SweepSeconds, _world.Manager);
        foreach (var (dx, dy, dz) in CubeCells.Offsets(Mill.CubeSize()).ToArray().Skip(1))
            Assert.Equal(Mill.CubeSource(), _world.IdAt(anchor.X + dx, anchor.Y + dy, anchor.Z + dz));
    }
}
