using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Spells;
using VoxelEngine.Magic;
using VoxelEngine.Tests.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>How a cast's stages are delivered and what a landing sets off (<see cref="SpellStages"/>), over a headless
/// server world with goblins as targets.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SpellStagesTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly float _ground;

    public SpellStagesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _ground = _world.Top + 1;
        var context = _world.Player.Context;
        context.Eye = new Vector3(4.5f, _ground + 1.6f, 4.5f);
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static SpellPart Part(string key) =>
        SpellPartRegistry.TryGetByKey(key) ?? throw new InvalidOperationException(key);

    private static SpellDesign Design(params string[][] stages) =>
        new(stages.Select(stage => stage.Select(Part)));

    [Fact]
    public void TheHitBudgetOnlyFallsAndEndsTheCast()
    {
        var run = new SpellRun(_world.Player.Context, Design(["element/fire", "shape/aura"]));
        var left = run.HitsLeft;
        Assert.True(left > 0);

        while (run.TakeHit())
        {
            Assert.Equal(left - 1, run.HitsLeft);
            left = run.HitsLeft;
        }

        Assert.Equal(0, run.HitsLeft);
        Assert.False(run.TakeHit());
        Assert.Equal(0, run.HitsLeft);
    }
}
