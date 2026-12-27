using System;
using System.Numerics;
using VoxelEngine.Effects.Sky;
using Xunit;
using VoxelEngine.WorldGen.Hell;

namespace VoxelEngine.Tests.Effects.Sky;

/// <summary>
/// The realm layers' sky and fog (<see cref="LayerClimate"/>): the hell tint is zero everywhere
/// above hell (the spawn, the caves, the barrier band) and grows continuously and monotonically
/// below it to full; the altitude shift is zero below the cloud slab and full at the sky islands;
/// both ease in and out over time without overshooting; and applied to a palette they leave it
/// untouched at zero, turn it to the hell color at full, and deepen the day blue without
/// brightening the night.
/// </summary>
public sealed class LayerClimateTests
{
    private const float HellTop = WorldGenerationConfig.HellTopY + 1f;

    [Fact]
    public void TheHellTintIsZeroAboveHellAndGrowsContinuouslyBelowIt()
    {
        Assert.Equal(0f, LayerClimate.HellTarget(64f));
        Assert.Equal(0f, LayerClimate.HellTarget(WorldGenerationConfig.SeaLevel));
        for (var y = WorldGenerationConfig.BarrierTopY; y >= WorldGenerationConfig.BarrierBottomY; y--)
            Assert.Equal(0f, LayerClimate.HellTarget(y));
        Assert.Equal(0f, LayerClimate.HellTarget(HellTop));

        var previous = LayerClimate.HellTarget(HellTop);
        for (var y = HellTop; y > HellTop - SkyConfig.HellFogRampBlocks * 3f; y -= 0.25f)
        {
            var value = LayerClimate.HellTarget(y);
            Assert.True(value >= previous, $"the tint fell at y {y}");
            Assert.True(value - previous < 0.05f, $"the tint jumped at y {y}");
            previous = value;
        }
        Assert.Equal(1f, LayerClimate.HellTarget(HellTop - SkyConfig.HellFogRampBlocks));
        Assert.Equal(1f, LayerClimate.HellTarget(-100000f));
    }

    [Fact]
    public void TheAltitudeShiftRisesFromTheCloudSlabToTheIslands()
    {
        Assert.Equal(0f, LayerClimate.AltitudeTarget(64f));
        Assert.Equal(0f, LayerClimate.AltitudeTarget(WorldGenerationConfig.CloudSlabTopY));
        Assert.Equal(1f, LayerClimate.AltitudeTarget(WorldGenerationConfig.SkyIslandBottomY));
        Assert.Equal(1f, LayerClimate.AltitudeTarget(WorldGenerationConfig.SkyIslandTopY));
        var mid = (WorldGenerationConfig.CloudSlabTopY + WorldGenerationConfig.SkyIslandBottomY) * 0.5f;
        Assert.InRange(LayerClimate.AltitudeTarget(mid), 0.01f, 0.99f);
        // The two never overlap: no height is both in hell and over the clouds
        Assert.Equal(0f, LayerClimate.AltitudeTarget(HellTop - 1000f));
    }

    [Fact]
    public void TheAmountsEaseInAndOutWithoutOvershooting()
    {
        const float dt = 1f / 60f;
        var amount = 0f;
        var previous = amount;
        for (var i = 0; i < 600; i++)
        {
            amount = LayerClimate.Ease(amount, 1f, dt);
            Assert.InRange(amount, previous, 1f);
            previous = amount;
        }
        Assert.True(amount > 0.99f, $"never eased in: {amount}");
        // One frame moves it only part of the way, so a teleport fades
        Assert.True(LayerClimate.Ease(0f, 1f, dt) < 0.5f);

        for (var i = 0; i < 600; i++)
        {
            amount = LayerClimate.Ease(amount, 0f, dt);
            Assert.InRange(amount, 0f, previous);
            previous = amount;
        }
        Assert.True(amount < 0.01f, $"never eased out: {amount}");
    }

    [Fact]
    public void ThePaletteIsUntouchedAtZeroRedInHellAndHazyBlueAloft()
    {
        var day = SkyPalette.Compute(1f, 0f);
        var night = SkyPalette.Compute(0f, 0f);
        var dusk = SkyPalette.Compute(0.5f, 1f, 1f);

        Assert.Equal(day, LayerClimate.Apply(day, 0f, 0f));
        Assert.Equal(dusk, LayerClimate.Apply(dusk, 0f, 0f));

        var hell = LayerClimate.Apply(dusk, 0f, 1f);
        Assert.True(Vector3.Distance(SkyConfig.HellFogColor, hell.Zenith) < 1e-5f);
        Assert.True(Vector3.Distance(SkyConfig.HellFogColor, hell.Horizon) < 1e-5f);
        Assert.Equal(Vector3.Zero, hell.Glow);
        Assert.True(hell.Zenith.X > hell.Zenith.Y && hell.Zenith.X > hell.Zenith.Z, "the hell fog is not red");

        // Aloft the sky pales into a haze, the horizon more than the zenith, which stays blue; the haze is no light of
        // its own, so no channel passes the brightest one and the night stays as dark
        var aloft = LayerClimate.Apply(day, 1f, 0f);
        Assert.True(Spread(aloft.Horizon) < Spread(day.Horizon), "the horizon is no paler aloft");
        Assert.True(Spread(aloft.Horizon) / MathF.Max(aloft.Horizon.Z, 1e-4f) < Spread(aloft.Zenith) / aloft.Zenith.Z,
            "the horizon is no hazier than the zenith");
        Assert.True(aloft.Zenith.Z > aloft.Zenith.X && aloft.Zenith.Z > aloft.Zenith.Y, "the zenith is no longer blue");
        foreach (var palette in new[] { day, night, dusk })
        {
            var hazed = LayerClimate.Apply(palette, 1f, 0f);
            Assert.True(Max(hazed.Zenith) <= MathF.Min(Max(palette.Zenith) * Max(SkyConfig.SkyAltitudeTint), 1f) + 1e-5f);
            Assert.True(Max(hazed.Horizon) <= MathF.Min(Max(palette.Horizon) * Max(SkyConfig.SkyAltitudeTint), 1f) + 1e-5f);
        }
        var aloftNight = LayerClimate.Apply(night, 1f, 0f);
        Assert.True(Luma(aloftNight.Zenith) < Luma(aloft.Zenith) * 0.1f, "the hazed night no longer reads as night");
        Assert.True(Luma(aloftNight.Horizon) < Luma(aloft.Horizon) * 0.1f, "the hazed night no longer reads as night");
    }

    private static float Max(Vector3 color) => MathF.Max(color.X, MathF.Max(color.Y, color.Z));

    private static float Spread(Vector3 color) => Max(color) - MathF.Min(color.X, MathF.Min(color.Y, color.Z));

    [Fact]
    public void TheFogClosesInAloftOnlyByTheAltitudeAndNeverOpensACloserFog()
    {
        foreach (var (near, far) in new[] { (LightingConfig.FogNearBlocks, LightingConfig.FogFarBlocks), (6f, 90f) })
        {
            Assert.Equal(near, LayerClimate.HazeFogNear(near, 0f));
            Assert.Equal(far, LayerClimate.HazeFogFar(far, 0f));
            var lastNear = near;
            var lastFar = far;
            for (var altitude = 0.1f; altitude <= 1f; altitude += 0.1f)
            {
                var hazeNear = LayerClimate.HazeFogNear(near, altitude);
                var hazeFar = LayerClimate.HazeFogFar(far, altitude);
                Assert.True(hazeNear <= lastNear && hazeFar <= lastFar, $"the fog opens at altitude {altitude}");
                Assert.True(hazeNear < hazeFar);
                lastNear = hazeNear;
                lastFar = hazeFar;
            }
        }

        // Among the islands the open air's fog is closer than on the ground; a fog already closer keeps its distance
        Assert.True(LayerClimate.HazeFogFar(LightingConfig.FogFarBlocks, 1f) < LightingConfig.FogFarBlocks);
        Assert.Equal(90f, LayerClimate.HazeFogFar(90f, 1f));
    }

    [Fact]
    public void HellLayersCountDownFromTheBarrierWithNoBottom()
    {
        Assert.Equal(-1, LayerClimate.HellLayerIndex(64f));
        Assert.Equal(-1, LayerClimate.HellLayerIndex(WorldGenerationConfig.BarrierBottomY));
        Assert.Equal(0, LayerClimate.HellLayerIndex(HellTop - 0.5f));
        for (var layer = 0; layer < 50; layer++)
        {
            Assert.Equal(layer, LayerClimate.HellLayerIndex(HellLayers.Top(layer) + 0.5f));
            Assert.Equal(layer, LayerClimate.HellLayerIndex(HellLayers.Bottom(layer) + 0.5f));
            Assert.Equal(layer + 1, LayerClimate.HellLayerIndex(HellLayers.Bottom(layer) - 0.5f));
        }
    }

    [Fact]
    public void HellsGlowIsNoneAboveHellGrowsWithItAndStaysADimEmber()
    {
        Assert.Equal(Vector3.Zero, LayerClimate.HellGlow(LayerClimate.HellTarget(HellTop + 10f)));
        var half = LayerClimate.HellGlow(0.5f);
        var full = LayerClimate.HellGlow(1f);
        Assert.True(Luma(half) > 0f && Luma(half) < Luma(full));
        Assert.Equal(full, LayerClimate.HellGlow(3f));
        // A warm light, and dim: no channel near white, so lava and glowing blocks still stand out
        Assert.True(full.X > full.Y && full.Y >= full.Z);
        Assert.True(full.X < 0.5f);
    }

    [Fact]
    public void TheSkysFloorLightsOnlyWhatNoSkylightReachesHighOverTheSurface()
    {
        // Nothing at any height the surface, its caves or hell lie at, however dark
        for (var y = -400f; y <= WorldGenerationConfig.CloudSlabTopY; y += 7f)
            Assert.Equal(0f, LayerClimate.SkyFloorShare(y, 0f, -1f));

        var previous = 0f;
        for (float y = WorldGenerationConfig.CloudSlabTopY; y <= WorldGenerationConfig.SkyIslandTopY; y += 1f)
        {
            var share = LayerClimate.SkyFloorShare(y, 0f, -1f);
            Assert.True(share >= previous && share - previous < 0.2f, $"the floor steps from {previous} to {share} at {y}");
            previous = share;
        }

        var hull = LayerClimate.SkyFloorShare(WorldGenerationConfig.SkyIslandBottomY, 0f, -1f);
        Assert.True(hull > 0f);
        Assert.Equal(previous, hull);
        // Where the sky reaches, its own light is all there is; a face looking down catches more than one looking up
        Assert.Equal(0f, LayerClimate.SkyFloorShare(WorldGenerationConfig.SkyIslandTopY, 1f, 1f));
        Assert.True(LayerClimate.SkyFloorShare(WorldGenerationConfig.SkyIslandTopY, 0f, 1f) < hull);

        // It is a share of the frame's ambient: dark at night, never as bright as the open air
        Assert.Equal(Vector3.Zero, LayerClimate.SkyFloor(Vector3.Zero));
        Assert.True(Luma(LayerClimate.SkyFloor(Vector3.One) * hull) < 1f);
    }

    [Fact]
    public void TheSkyDeepensDownwardAloftAndNowhereElse()
    {
        var sun = Vector3.Normalize(new Vector3(0.4f, 0.8f, 0.1f));
        var level = Vector3.UnitX;
        var down = -Vector3.UnitY;
        var day = SkyPalette.Compute(1f, 0f);
        Assert.Equal(day.Sample(level, sun), day.Sample(down, sun));
        var hell = LayerClimate.Apply(day, 1f, 1f);
        Assert.Equal(hell.Sample(level, sun), hell.Sample(down, sun));

        var aloft = LayerClimate.Apply(day, 1f, 0f);
        Assert.True(Luma(aloft.Sample(down, sun)) < Luma(aloft.Sample(level, sun)), "the gaps between the islands are as pale as the horizon");
        Assert.Equal(LayerClimate.Apply(day, 1f, 0f).Horizon, aloft.Sample(level, sun));
    }

    private static float Luma(Vector3 c) => 0.3f * c.X + 0.59f * c.Y + 0.11f * c.Z;
}
