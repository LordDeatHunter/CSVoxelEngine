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
    public void TheFrozenSurfaceIsColdAndItsDeepRockSheltered()
    {
        Assert.Equal(ColdLevel.Frozen, Sample(StandAt(-8, -8)).Cold);
        var deepY = _world.Top - ClimateConfig.ShelterDepthBlocks - 4;
        Assert.Equal((HeatLevel.None, ColdLevel.None), ClimateProbe.ZoneAt(_world.Manager, -8, deepY, -8));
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
    public void AnEyeOverAnUnloadedChunkIsMild()
    {
        var far = new Vector3(Chunk.Size * 40 + 0.5f, _world.Top + 1 + Camera.EyeHeight, 0.5f);
        Assert.Null(_world.Manager.ChunkAt((int)far.X, (int)far.Y, (int)far.Z));
        Assert.Equal(ClimateConditions.Mild, Sample(far));
    }
}
