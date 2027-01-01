using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Barrels;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The boiler and the steam engine (plans/TODO.md P-19) in a live world: an engine against a boiler turns its network
/// only while the boiler is lit and water stands against it or a fluid pipe brings it, and carries a bigger load than any
/// other source.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SteamEngineWorldTests : IDisposable
{
    private readonly SupportTestWorld _world;

    public SteamEngineWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
    }

    public void Dispose() => _world.Dispose();

    private static BlockType Boiler => ContentRegistry.RequireBlock("boiler");
    private static BlockType Engine => ContentRegistry.RequireBlock("steam_engine");
    private Vector3 _anchor;
    private (int X, int Y, int Z) _shaft;

    // A converted boiler at (3, top + 1, 2) with an engine on its east side and a shaft beyond it
    private World BuildBoilerAndEngine()
    {
        _anchor = new Vector3(3, _world.Top + 1, 2);
        _world.Load(9, _world.Top + 3, 6);
        foreach (var (dx, dy, dz) in CubeCells.Offsets(Boiler.CubeSize()))
            _world.Set((int)_anchor.X + dx, (int)_anchor.Y + dy, (int)_anchor.Z + dz, Boiler.CubeSource());
        Assert.True(_world.World.Edits.TryConvertMultiblock(_anchor + new Vector3(1, 1, Boiler.CubeSize() - 1),
            Vector3.UnitZ, Boiler, -Vector3.UnitZ));
        var world = _world.World;
        Assert.True(world.Interactions.TryTrackKilnAt((int)_anchor.X, (int)_anchor.Y, (int)_anchor.Z, out _));

        var (x, y, z) = ((int)_anchor.X + Boiler.CubeSize(), (int)_anchor.Y, (int)_anchor.Z);
        const byte alongX = 2;
        _world.Set(x, y, z, Engine.Id, alongX);
        _world.Set(x + 1, y, z, ContentRegistry.RequireBlock("shaft").Id, alongX);
        _shaft = (x + 1, y, z);
        return world;
    }

    private float Speed()
    {
        _world.World.Stations.Power.Update(PowerConfig.SweepSeconds, _world.Manager, authoritative: true);
        return _world.World.Stations.Power.SpeedAt(_shaft);
    }

    private void Light()
    {
        Assert.True(_world.World.Stations.Kilns.TryAddFuel(_anchor, ContentRegistry.RequireItem("coal")));
        Assert.True(_world.World.Stations.Kilns.Ignite(_anchor));
    }

    [Fact]
    public void AnEngineTurnsOnlyWhileTheBoilerAgainstItIsLitAndWatered()
    {
        var world = BuildBoilerAndEngine();
        var (y, z) = (_shaft.Y, _shaft.Z);

        // Cold and dry, then lit but dry: still
        Assert.Equal(0f, Speed());
        Light();
        Assert.Equal(0f, Speed());

        // Water against its west side: it steams
        _world.Set((int)_anchor.X - 1, y, z, ContentRegistry.RequireBlock("water").Id, FluidState.Source);
        Assert.True(Speed() > 0f, "a lit, watered boiler steamed no engine");
        Assert.True(world.Stations.Power.NetworkAt((_shaft.X - 1, y, z))!.Capacity >= Engine.Power!.Capacity);
        foreach (var source in BlockType.Types.Values)
            if (source.Power is { IsSource: true } power && source.Id != Engine.Id)
                Assert.True(Engine.Power.Capacity > power.Capacity, $"{source.Name} carries as much as the steam engine");
    }

    /// <summary>
    /// A lit boiler whose only water comes through a fluid pipe (placed for real, so its arm comes from the pipe shape)
    /// pulling from a source drives the engine, whether the pipe reaches the boiler's anchor cell or a part cell; cutting
    /// the pipe's side toward the boiler stops it, and the water is never used up.
    /// </summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public void AFluidPipeBringingWaterToAnyBoilerCellSteamsTheEngine(int dy, int dz)
    {
        var world = BuildBoilerAndEngine();
        Light();
        Assert.Equal(0f, Speed());

        // Water three cells west of the boiler, two pipes leading from it to the boiler's west face at (dy, dz)
        var (y, z) = ((int)_anchor.Y + dy, (int)_anchor.Z + dz);
        var (water, far, near) = ((int)_anchor.X - 3, (int)_anchor.X - 2, (int)_anchor.X - 1);
        var against = _world.IdAt(near + 1, y, z);
        Assert.Equal(dy == 0 && dz == 0, against == Boiler.Id);
        _world.Set(water, y, z, ContentRegistry.RequireBlock("water").Id, FluidState.Source);
        var pipe = ContentRegistry.RequireBlock("fluid_pipe").Id;
        Assert.True(_world.Place(pipe, new Vector3(near + 1, y, z), -Vector3.UnitX));
        Assert.True(_world.Place(pipe, new Vector3(near, y, z), -Vector3.UnitX));
        Assert.Equal(pipe, _world.IdAt(far, y, z));
        const int west = 2, east = 3;
        Assert.True(world.Interactions.SideConfig.Apply((far, y, z), west, SideRole.Input, connected: true));

        Assert.True(Speed() > 0f, "a boiler watered by a fluid pipe steamed no engine");

        // A few transfers later the source is still there: the boiler drinks nothing
        var barrels = new BarrelManager();
        var use = (IItemUseWorld)world.ItemUse;
        for (var i = 0; i < 4; i++)
            world.Stations.FluidPipes.Update(PipeConfig.FluidTransferSeconds, _world.Manager, barrels, use.ScoopFluidCell,
                use.PourFluidCell);
        Assert.True(BlockType.IsFluid(_world.IdAt(water, y, z)) && FluidState.IsSource(_world.StateAt(water, y, z)),
            "the piped boiler used its water up");
        Assert.True(Speed() > 0f);

        // The wrench cuts the pipe's side toward the boiler: dry again
        Assert.True(world.Interactions.SideConfig.Apply((near, y, z), east, SideRole.Output, connected: false));
        Assert.Equal(0f, Speed());
    }
}
