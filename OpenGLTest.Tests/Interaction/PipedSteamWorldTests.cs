using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Arcana;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// An alembic a boiler does not touch, with a gas pipe between them: it smelts on the boiler's steam, stops on the very
/// next tick when the pipe is broken or cut, the fire goes out or the water goes, and no steam ever lies in its glass or
/// fills an orb.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PipedSteamWorldTests : IDisposable
{
    private const int West = 2, East = 3;

    private readonly SupportTestWorld _world;
    private readonly Vector3 _anchor;
    private readonly (int X, int Y, int Z) _water;
    private readonly (int X, int Y, int Z) _firstPipe;
    private readonly (int X, int Y, int Z) _lastPipe;
    private readonly (int X, int Y, int Z) _alembic;
    private readonly RecordingArcanaOutlet _outlet;

    // A lit boiler at (3, top + 1, 2) with water on its west side; three gas pipes from its upper east side to an
    // alembic's glass
    public PipedSteamWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _outlet = new RecordingArcanaOutlet(_world.World.Stations.Pipes.Ports);
        _anchor = new Vector3(3, _world.Top + 1, 2);
        _world.Load(9, _world.Top + 3, 6);
        var boiler = ContentRegistry.RequireBlock("boiler");
        foreach (var (dx, dy, dz) in CubeCells.Offsets(boiler.CubeSize()))
            _world.Set((int)_anchor.X + dx, (int)_anchor.Y + dy, (int)_anchor.Z + dz, boiler.CubeSource());
        Assert.True(_world.World.Edits.TryConvertMultiblock(_anchor + new Vector3(1, 1, boiler.CubeSize() - 1),
            Vector3.UnitZ, boiler, -Vector3.UnitZ));
        Assert.True(_world.World.Interactions.TryTrackKilnAt((int)_anchor.X, (int)_anchor.Y, (int)_anchor.Z, out _));

        var (y, z) = ((int)_anchor.Y, (int)_anchor.Z);
        _water = ((int)_anchor.X - 1, y, z);
        _world.Set(_water.X, y, z, Block("water"), FluidState.Source);
        _firstPipe = ((int)_anchor.X + boiler.CubeSize(), y + 1, z);
        _lastPipe = (_firstPipe.X + 2, y + 1, z);
        for (var x = _firstPipe.X; x <= _lastPipe.X; x++) _world.Set(x, y + 1, z, Block("gas_pipe"));
        _alembic = (_lastPipe.X + 1, y, z);
        _world.Set(_alembic.X, y, z, Block("alembic"));
        _world.Set(_alembic.X, y + 1, z, Block("alembic_upper"));
        Works.Alembics.Ensure(_alembic, Block("alembic"));
    }

    public void Dispose() => _world.Dispose();

    private static ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;

    private ArcanaWorks Works => _world.World.Stations.Works;

    private void Light()
    {
        Assert.True(_world.World.Stations.Kilns.TryAddFuel(_anchor, ContentRegistry.RequireItem("coal")));
        Assert.True(_world.World.Stations.Kilns.Ignite(_anchor));
    }

    // One tick of the works, and how near steam the alembic was in it
    private SteamReach Tick(float seconds = 0.05f)
    {
        Works.Update(seconds, _world.Manager, _world.World.Stations.SteamAtAlembic, _outlet);
        return Works.Alembics.StateAt(_alembic)!.Steam;
    }

    [Fact]
    public void AnAlembicSmeltsOnTheSteamAGasPipeBringsFromALitWateredBoiler()
    {
        Works.Alembics.TryInsert(_alembic, Block("alembic"), ContentRegistry.RequireItem("coal").Id, 1);
        for (var t = 0f; t < ArcanaWorksConfig.SmeltSeconds * 2; t += 0.1f) Assert.Equal(SteamReach.Unlit, Tick(0.1f));
        Assert.Equal(1, Works.Alembics.StateAt(_alembic)!.InputCount);

        Light();
        for (var t = 0f; t < ArcanaWorksConfig.SmeltSeconds + 0.2f; t += 0.1f) Assert.Equal(SteamReach.Steams, Tick(0.1f));
        Assert.Equal(0, Works.Alembics.StateAt(_alembic)!.InputCount);
        Assert.NotEmpty(Works.Alembics.StateAt(_alembic)!.Gas.Layers);
    }

    [Fact]
    public void ThePipedSteamEndsOnTheNextTickWithoutThePipeTheFireOrTheWater()
    {
        Light();
        Assert.Equal(SteamReach.Steams, Tick());

        // The middle pipe broken, then set back
        Assert.True(_world.Break(_firstPipe.X + 1, _firstPipe.Y, _firstPipe.Z));
        Assert.Equal(SteamReach.NoBoiler, Tick());
        _world.Set(_firstPipe.X + 1, _firstPipe.Y, _firstPipe.Z, Block("gas_pipe"));
        Assert.Equal(SteamReach.Steams, Tick());

        // The water gone, then back
        _world.Set(_water.X, _water.Y, _water.Z, 0);
        Assert.Equal(SteamReach.Dry, Tick());
        _world.Set(_water.X, _water.Y, _water.Z, Block("water"), FluidState.Source);
        Assert.Equal(SteamReach.Steams, Tick());

        // The fire out
        _world.World.Stations.Kilns.StateAt((int)_anchor.X, (int)_anchor.Y, (int)_anchor.Z)!.Lit = false;
        Assert.Equal(SteamReach.Unlit, Tick());
    }

    [Fact]
    public void APipesSidesDecideWhereItDrawsAndDeliversSteam()
    {
        Light();
        var sides = _world.World.Interactions.SideConfig;
        Assert.Equal(SteamReach.Steams, Tick());

        // Drawing at the boiler and delivering at the alembic carries it
        Assert.True(sides.Apply(_firstPipe, West, SideRole.Input, connected: true));
        Assert.True(sides.Apply(_lastPipe, East, SideRole.Output, connected: true));
        Assert.Equal(SteamReach.Steams, Tick());

        // Delivering at the boiler, or drawing at the alembic, does not
        Assert.True(sides.Apply(_firstPipe, West, SideRole.Output, connected: true));
        Assert.Equal(SteamReach.NoBoiler, Tick());
        Assert.True(sides.Apply(_firstPipe, West, SideRole.Both, connected: true));
        Assert.True(sides.Apply(_lastPipe, East, SideRole.Input, connected: true));
        Assert.Equal(SteamReach.NoBoiler, Tick());

        // Nor does a side switched off
        Assert.True(sides.Apply(_lastPipe, East, SideRole.Both, connected: false));
        Assert.Equal(SteamReach.NoBoiler, Tick());
    }

    [Fact]
    public void SteamIsNoGas()
    {
        Light();
        for (var i = 0; i < 40; i++) Assert.Equal(SteamReach.Steams, Tick(ArcanaWorksConfig.GasTransferSeconds));
        Assert.Empty(Works.Alembics.StateAt(_alembic)!.Gas.Layers);
    }
}
