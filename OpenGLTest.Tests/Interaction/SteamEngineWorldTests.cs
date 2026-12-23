using System;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Power;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The boiler and the steam engine (plans/TODO.md P-19) in a live world: an engine against a boiler turns its network
/// only while the boiler is lit and water stands against it, and carries a bigger load than any other source.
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

    [Fact]
    public void AnEngineTurnsOnlyWhileTheBoilerAgainstItIsLitAndWatered()
    {
        var boiler = ContentRegistry.RequireBlock("boiler");
        var anchor = new Vector3(3, _world.Top + 1, 2);
        _world.Load(9, _world.Top + 3, 6);
        foreach (var (dx, dy, dz) in Multiblock.Offsets(boiler.MultiblockSize))
            _world.Set((int)anchor.X + dx, (int)anchor.Y + dy, (int)anchor.Z + dz, boiler.MultiblockSourceId);
        Assert.True(_world.World.Edits.TryConvertMultiblock(anchor + new Vector3(1, 1, boiler.MultiblockSize - 1),
            Vector3.UnitZ, boiler.MultiblockSourceId, boiler.Id, -Vector3.UnitZ));
        var world = _world.World;
        Assert.True(world.Interactions.TryTrackKilnAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z, out _));

        // An engine on the boiler's east side with a shaft beyond it
        var (x, y, z) = ((int)anchor.X + boiler.MultiblockSize, (int)anchor.Y, (int)anchor.Z);
        const byte alongX = 2;
        var engine = ContentRegistry.RequireBlock("steam_engine");
        _world.Set(x, y, z, engine.Id, alongX);
        _world.Set(x + 1, y, z, ContentRegistry.RequireBlock("shaft").Id, alongX);
        float Speed()
        {
            world.Power.Update(PowerConfig.SweepSeconds, _world.Manager, authoritative: true);
            return world.Power.SpeedAt((x + 1, y, z));
        }

        // Cold and dry, then lit but dry: still
        Assert.Equal(0f, Speed());
        Assert.True(world.Kilns.TryAddFuel(anchor, ContentRegistry.RequireItem("coal")));
        Assert.True(world.Kilns.Ignite(anchor));
        Assert.Equal(0f, Speed());

        // Water against its west side: it steams
        _world.Set((int)anchor.X - 1, y, z, ContentRegistry.RequireBlock("water").Id,
            VoxelEngine.Simulation.Fluids.FluidState.Source);
        Assert.True(Speed() > 0f, "a lit, watered boiler steamed no engine");
        Assert.True(world.Power.NetworkAt((x, y, z))!.Capacity >= engine.Power!.Capacity);
        foreach (var source in BlockType.Types.Values)
            if (source.Power is { IsSource: true } power && source.Id != engine.Id)
                Assert.True(engine.Power.Capacity > power.Capacity, $"{source.Name} carries as much as the steam engine");
    }
}
