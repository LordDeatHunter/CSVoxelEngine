using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.Player.Climate;
using VoxelEngine.Tests.Interaction;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Player.Climate;

/// <summary>
/// The climate read off a world (<see cref="ClimateProbe"/>), on a frozen stone plateau: its surface is the frozen
/// cold and its deep rock is sheltered; a lit fire warms a body near it and not far from it; a brazier warms in the
/// open, a torch only under a roof; a roof keeps the falling snow off; and an eye over a chunk that is not loaded is
/// mild. In the "Worldgen seed" collection because the world it builds reads worldgen around the plateau.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ClimateProbeTests : IClassFixture<ClimateProbeTests.FrozenPlateau>
{
    private static readonly IReadOnlyList<IReadOnlyList<Vector3>> NoFires = [];

    /// <summary>One frozen plateau for the whole class (a world is slow to build and tear down); every test stands
    /// on its own spot, far enough from the others that their blocks and fires do not reach it.</summary>
    public sealed class FrozenPlateau : IDisposable
    {
        public FrozenPlateau()
        {
            TestContent.EnsureLoaded();
            World = new SupportTestWorld(Biome.Frozen);
        }

        internal SupportTestWorld World { get; }

        public void Dispose() => World.Dispose();
    }

    private readonly SupportTestWorld _world;

    public ClimateProbeTests(FrozenPlateau plateau) => _world = plateau.World;

    // A fresh probe's first sample scans at once
    private ClimateConditions Sample(Vector3 eye, ClimateSky sky = default,
        IReadOnlyList<IReadOnlyList<Vector3>>? fires = null) =>
        new ClimateProbe().Sample(0.05f, _world.Manager, eye, inWater: false, sky, fires ?? NoFires);

    // The eye of a body standing on the plateau at the spot (x, z), with its chunks loaded
    private Vector3 StandAt(int x, int z)
    {
        var eye = new Vector3(x + 0.5f, _world.Top + 1 + Camera.EyeHeight, z + 0.5f);
        _world.Load(x, (int)eye.Y, z);
        return eye;
    }

    [Fact]
    public void TheFrozenDeepIsAsColdAsItsSurfaceButOutOfTheNightAndTheStorm()
    {
        var blizzard = new ClimateSky(Night: true, Precipitation: 1f, Storm: 1f);
        var surface = Sample(StandAt(-8, -8), blizzard);
        Assert.Equal((ColdLevel.Frozen, true, 1f, 1f), (surface.Cold, surface.Night, surface.Precipitation, surface.Storm));

        var deepY = _world.Top - ClimateConfig.ShelterDepthBlocks - 4;
        _world.Load(-8, deepY, -8);
        var deep = Sample(new Vector3(-7.5f, deepY + 0.5f, -7.5f), blizzard);
        Assert.Equal((ColdLevel.Frozen, false, 0f, 0f), (deep.Cold, deep.Night, deep.Precipitation, deep.Storm));
    }

    [Fact]
    public void ALitFireWarmsABodyNearItAndNotFarFromIt()
    {
        var eye = StandAt(8, -8);
        IReadOnlyList<Vector3> near = [new Vector3(10, _world.Top + 1, -8)];
        IReadOnlyList<Vector3> far = [new Vector3(8 + ClimateConfig.CampfireWarmRadius + 4, _world.Top + 1, -8)];

        Assert.True(Sample(eye, fires: [near]).Warmed);
        Assert.False(Sample(eye, fires: [far]).Warmed);
    }

    [Fact]
    public void ABrazierWarmsInTheOpenAndATorchOnlyUnderARoof()
    {
        var eye = StandAt(8, 8);
        var feetY = _world.Top + 1;

        _world.Set(10, feetY, 8, ContentRegistry.RequireBlock("torch").Id);
        Assert.False(Sample(eye).Warmed);
        _world.Set(8, feetY + 3, 8, _world.Stone);
        Assert.True(Sample(eye).Warmed);

        _world.Set(10, feetY, 8, 0);
        _world.Set(8, feetY + 3, 8, 0);
        Assert.False(Sample(eye).Warmed);
        _world.Set(10, feetY, 8, ContentRegistry.RequireBlock("brazier").Id);
        Assert.True(Sample(eye).Warmed);
        _world.Set(10, feetY, 8, 0);
    }

    [Fact]
    public void ARoofKeepsTheSnowOff()
    {
        var eye = StandAt(24, 24);
        var snowing = new ClimateSky(Night: false, Precipitation: 1f);

        Assert.Equal(1f, Sample(eye, snowing).Precipitation);
        _world.Set(24, _world.Top + 4, 24, _world.Stone);
        Assert.Equal(0f, Sample(eye, snowing).Precipitation);
        _world.Set(24, _world.Top + 4, 24, 0);
    }

    [Fact]
    public void HotWaterWarmsABodyInItAtAFrozenNightAndForAWhileAfterItClimbsOut()
    {
        // A pit on the plateau, sulfur at its bottom and water over it to the chest
        var eye = StandAt(-12, 26);
        var (x, z) = (-12, 26);
        var water = ContentRegistry.RequireBlock("water").Id;
        _world.Set(x, _world.Top - 1, z, ContentRegistry.RequireBlock("sulfur_block").Id);
        _world.Set(x, _world.Top, z, water);
        _world.Set(x, _world.Top + 1, z, water);
        var soak = eye with { Y = eye.Y - 1f };
        var night = new ClimateSky(Night: true, Precipitation: 0f);
        var probe = new ClimateProbe();
        var exposure = new ClimateExposure();
        exposure.Set(0f, 1f);

        // In the water, with no worn warmth, the frozen night's cold drains away
        var inSpring = probe.Sample(0.05f, _world.Manager, soak, inWater: true, night, NoFires);
        Assert.Equal(ColdLevel.Frozen, inSpring.Cold);
        Assert.True(inSpring.Warmed);
        for (var t = 0f; t < 5f; t += 0.05f)
            exposure.Step(0.05f, inSpring, ClimateProtection.None);
        Assert.True(exposure.Cold < 1f);

        // Plain water in the same cold does not warm
        _world.Set(x, _world.Top - 1, z, _world.Stone);
        Assert.False(new ClimateProbe().Sample(0.05f, _world.Manager, soak, inWater: true, night, NoFires).Warmed);
        _world.Set(x, _world.Top - 1, z, ContentRegistry.RequireBlock("sulfur_block").Id);

        // Out of the water the warmth lasts a while, then the cold takes over
        var dry = StandAt(-12, 12);
        var dt = ClimateConfig.ProbeSeconds;
        var elapsed = 0f;
        while (elapsed + dt < ClimateConfig.HotWaterAfterglowSeconds)
        {
            Assert.True(probe.Sample(dt, _world.Manager, dry, inWater: false, night, NoFires).Warmed,
                $"the warmth ran out {elapsed:0.0}s after the soak");
            elapsed += dt;
        }
        for (var i = 0; i < 4; i++)
            probe.Sample(dt, _world.Manager, dry, inWater: false, night, NoFires);
        Assert.False(probe.Sample(dt, _world.Manager, dry, inWater: false, night, NoFires).Warmed);

        _world.Set(x, _world.Top - 1, z, _world.Stone);
        _world.Set(x, _world.Top, z, _world.Stone);
        _world.Set(x, _world.Top + 1, z, 0);
    }

    [Fact]
    public void AnEyeOverAnUnloadedChunkIsMild()
    {
        var far = new Vector3(Chunk.Size * 40 + 0.5f, _world.Top + 1 + Camera.EyeHeight, 0.5f);
        Assert.Null(_world.Manager.ChunkAt((int)far.X, (int)far.Y, (int)far.Z));
        Assert.Equal(ClimateConditions.Mild, Sample(far));
    }
}
