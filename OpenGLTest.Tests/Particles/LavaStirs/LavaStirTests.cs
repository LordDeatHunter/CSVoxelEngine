using System.IO;
using System.Numerics;
using System.Text.RegularExpressions;
using VoxelEngine.Particles.LavaStirs;
using Xunit;

namespace VoxelEngine.Tests.Particles.LavaStirs;

/// <summary>A lava disturbance's shape (<see cref="LavaStir"/>), the store that ages the ones left behind
/// (<see cref="LavaStirSystem"/>) and what the lava shader is handed (<see cref="LavaStirField"/>).</summary>
public sealed class LavaStirTests
{
    private static readonly LavaStir Disc = new(new Vector3(10f, 5f, 10f), 3f, new Vector2(1f, 0f), 0.5f, 0.1f, 0.8f);

    [Fact]
    public void ADiscIsStrongestAtItsMiddleAndGoneAtItsEdgeSoTheSurfaceNeverSteps()
    {
        var last = float.MaxValue;
        for (var distance = 0f; distance <= Disc.Radius; distance += Disc.Radius / 30f)
        {
            var weight = Disc.Weight(distance);
            Assert.InRange(weight, 0f, 1f);
            Assert.True(weight <= last, $"the weight rose again at {distance}");
            last = weight;
        }

        Assert.Equal(1f, Disc.Weight(0f), 4);
        Assert.Equal(0f, Disc.Weight(Disc.Radius), 4);
        Assert.Equal(0f, Disc.Weight(Disc.Reach + 5f), 4);
        Assert.Equal(0f, Disc.HeightAt(new Vector2(Disc.Center.X + Disc.Reach, Disc.Center.Z)), 4);
    }

    [Fact]
    public void ARingActsOnlyInItsBandAndLeavesItsMiddleAlone()
    {
        var ring = Disc with { RingRadius = 6f, RingWidth = 1.5f };
        Assert.Equal(1f, ring.Weight(ring.RingRadius), 4);
        Assert.Equal(0f, ring.Weight(0f), 4);
        Assert.Equal(0f, ring.Weight(ring.RingRadius - ring.RingWidth), 4);
        Assert.Equal(0f, ring.Weight(ring.Reach), 4);
        Assert.True(ring.Reach > ring.RingRadius);
    }

    [Fact]
    public void AHeldStirLastsOnlyTheFrameItsMakerHoldsIt()
    {
        var stirs = new LavaStirSystem();
        stirs.Begin();
        stirs.Hold(Disc);
        stirs.Update(0.016f);
        Assert.Single(stirs.Stirs);

        stirs.Begin();
        stirs.Update(0.016f);
        Assert.Empty(stirs.Stirs);
    }

    [Fact]
    public void AStirLeftBehindSpreadsAndSettlesByItselfAndThenIsGone()
    {
        var stirs = new LavaStirSystem();
        const float seconds = 2f;
        stirs.Leave(Disc, seconds, spread: 2f);

        var lastRadius = Disc.Radius;
        var lastHeat = Disc.Heat;
        var lastHeave = Disc.Heave;
        for (var age = 0f; age < seconds - 0.2f; age += 0.1f)
        {
            stirs.Begin();
            stirs.Update(0.1f);
            var now = Assert.Single(stirs.Stirs);
            Assert.True(now.Radius > lastRadius, "the patch stopped widening");
            Assert.True(now.Heat < lastHeat, "the crust stopped closing");
            Assert.True(now.Heave < lastHeave, "the surface stopped settling");
            Assert.Equal(Disc.Center, now.Center);
            (lastRadius, lastHeat, lastHeave) = (now.Radius, now.Heat, now.Heave);
        }

        for (var i = 0; i < 5; i++)
        {
            stirs.Begin();
            stirs.Update(0.1f);
        }
        Assert.Empty(stirs.Stirs);
    }

    [Fact]
    public void ARingLeftWithANegativeSpreadClosesIn()
    {
        var stirs = new LavaStirSystem();
        stirs.Leave(Disc with { RingRadius = 5f, RingWidth = 1f }, 2f, spread: -4f);
        stirs.Begin();
        stirs.Update(1f);
        var now = Assert.Single(stirs.Stirs);
        Assert.InRange(now.RingRadius, 0.01f, 4.99f);
    }

    [Fact]
    public void LeavingMoreThanTheCapDropsTheOldestNeverTheNewest()
    {
        var stirs = new LavaStirSystem();
        for (var i = 0; i < SurfaceShadingConfig.LavaStirMax + 5; i++)
            stirs.Leave(Disc with { Center = new Vector3(i, 0f, 0f) }, 10f, 1f);
        stirs.Begin();
        stirs.Update(0.01f);

        Assert.Equal(SurfaceShadingConfig.LavaStirMax, stirs.Stirs.Count);
        Assert.Contains(stirs.Stirs, s => s.Center.X == SurfaceShadingConfig.LavaStirMax + 4);
        Assert.DoesNotContain(stirs.Stirs, s => s.Center.X == 0f);
    }

    [Fact]
    public void TheShaderIsHandedNothingForAStirOutOfSightAndNeverMoreThanItsArrayHolds()
    {
        var field = new LavaStirField();
        var far = Disc.Center + new Vector3(SurfaceShadingConfig.LavaStirViewBlocks + Disc.Reach + 10f, 0f, 0f);
        field.Pack([Disc], far);
        Assert.Equal(0, field.Count);

        var many = new LavaStir[SurfaceShadingConfig.LavaStirMax * 2];
        System.Array.Fill(many, Disc);
        field.Pack(many, Disc.Center);
        Assert.Equal(SurfaceShadingConfig.LavaStirMax, field.Count);
        Assert.Equal(Disc.Radius, field.Shapes[0].W);
        Assert.Equal(Disc.Heave, field.Flows[0].W);
        Assert.Equal(Disc.Heat, field.Heats[0].X);
    }

    [Theory]
    [InlineData("test-vertex.glsl")]
    [InlineData("test-fragment.glsl")]
    public void BothShaderStagesDeclareTheArraySizeTheFieldPacks(string file)
    {
        var source = File.ReadAllText(Path.Combine(TestContent.FindAssetsRoot(), "shaders", file));
        var declared = Regex.Match(source, @"const int MaxLavaStirs = (\d+);");
        Assert.True(declared.Success, $"{file} lost its MaxLavaStirs");
        Assert.Equal(SurfaceShadingConfig.LavaStirMax, int.Parse(declared.Groups[1].Value));
    }
}
