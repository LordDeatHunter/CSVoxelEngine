using System;
using System.Numerics;
using VoxelEngine.Particles;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Weather;
using Xunit;

namespace VoxelEngine.Tests.Weather;

/// <summary>
/// Rain on water (<see cref="RainRipples"/>): a drop lands on the first cell that stops rain and dimples it only when
/// that is water, so a roof, the ground or lava takes it without a ripple; rain over open water spawns ripples at the
/// water's top, more rain spawns more, and no rain spawns none.
/// </summary>
public sealed class RainRipplesTests
{
    private readonly ChunkManager _manager;
    private readonly ushort _water;

    public RainRipplesTests()
    {
        TestContent.EnsureLoaded();
        (_manager, _) = MeshTestWorld.WalledArea();
        _water = ContentRegistry.RequireBlock("water").Id;
        var chunk = _manager.Chunks[Vector3.Zero];
        // A pool over the whole chunk floor, two deep
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < 2; y++)
        for (var z = 0; z < Chunk.Size; z++)
            chunk.SetBlockRaw(x, y, z, _water, FluidState.Source);
    }

    [Fact]
    public void ADropDimplesOnlyWaterItLandsOnFirst()
    {
        var chunk = _manager.Chunks[Vector3.Zero];
        Assert.True(RainRipples.TryLandOnWater(_manager, 8, 8, 15, 0, out var top));
        Assert.Equal(_manager.GetFluidColumnTopGlobal(8, 1, 8), top, 3);

        // A roof over the pool takes the drop
        chunk.SetBlockRaw(4, 10, 4, ContentRegistry.RequireBlock("stone").Id, 0);
        Assert.False(RainRipples.TryLandOnWater(_manager, 4, 4, 15, 0, out _));

        // So does lava, which is a fluid but no water
        chunk.SetBlockRaw(12, 1, 12, ContentRegistry.RequireBlock("lava").Id, FluidState.Source);
        Assert.False(RainRipples.TryLandOnWater(_manager, 12, 12, 15, 0, out _));

        // A column the box ends above never lands
        Assert.False(RainRipples.TryLandOnWater(_manager, 8, 8, 15, 5, out _));
    }

    [Fact]
    public void RainOverOpenWaterSpawnsRipplesAtItsTopAndMoreRainSpawnsMore()
    {
        var eye = new Vector3(8f, 8f, 8f);
        var top = _manager.GetFluidColumnTopGlobal(8, 1, 8);

        Assert.Equal(0, Run(0f, eye, new RippleSystem(), seed: 1));

        var light = new RippleSystem();
        var heavy = new RippleSystem();
        var lightCount = Run(0.25f, eye, light, seed: 2);
        var heavyCount = Run(1f, eye, heavy, seed: 2);
        Assert.True(lightCount > 0, "light rain over open water never dimpled it");
        Assert.True(heavyCount > lightCount, $"heavy rain spawned {heavyCount}, light rain {lightCount}");
        foreach (var ripple in heavy.Ripples)
            Assert.Equal(top, ripple.Position.Y, 3);
    }

    // Ten seconds of rain at 60 frames a second; returns every ripple spawned, whatever the ripple cap keeps
    private int Run(float rain, Vector3 eye, RippleSystem ripples, int seed)
    {
        var rainRipples = new RainRipples();
        var random = new Random(seed);
        var spawned = 0;
        for (var frame = 0; frame < 600; frame++)
            spawned += rainRipples.Update(1f / 60f, rain, eye, _manager, ripples, random);
        return spawned;
    }
}
