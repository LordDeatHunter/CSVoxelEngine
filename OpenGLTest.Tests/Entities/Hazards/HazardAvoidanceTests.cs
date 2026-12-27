using System;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Hazards;
using Xunit;

namespace VoxelEngine.Tests.Entities.Hazards;

/// <summary>A mob that moves by itself keeps out of what would hurt it (<see cref="HazardSteering"/>).</summary>
public sealed class HazardAvoidanceTests
{
    public HazardAvoidanceTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    // The strip lies across the straight way from the mob to its target
    private const float FromX = 3.5f, StripMinX = 8f, FarX = 15.5f, Z = 8.5f;

    private static Goblin GoblinAt(float x) =>
        new(EntityRegistry.Require("goblin"), HazardWorld.Standing(x, Z, Goblin.Height), 0, spawnIn: false);

    private static bool InHarm(Mob mob, HazardWorld world) => HarmProbe.Hurts(mob.Footprint, mob.Footprint.Feet, world.Chunks);

    // Runs the mob, with the hazards its manager bills, and calls back after every frame
    private static void Run(Mob mob, Action step, HazardWorld world, float seconds, Func<float, bool> goOn)
    {
        for (var t = 0f; t < seconds && !mob.IsDead; t += Dt)
        {
            step();
            mob.UpdateHazards(Dt, world.Chunks);
            if (!goOn(t)) return;
        }
    }

    [Theory]
    [InlineData("lava")]
    [InlineData("spill")]
    [InlineData("thorns")]
    [InlineData("campfire")]
    public void AWalkerGoesRoundWhatWouldHurtItAndArrivesUnhurt(string hazard)
    {
        var world = new HazardWorld();
        world.Lay(hazard, 8, 9, 4, 12);
        var goblin = GoblinAt(FromX);
        var target = HazardWorld.Somebody(FarX, Z);

        Run(goblin, () => goblin.Update(Dt, world.Chunks, target), world, 20f, _ =>
        {
            Assert.False(InHarm(goblin, world), $"it walked into the {hazard} at {goblin.Position}");
            return goblin.Position.X < 12f;
        });

        Assert.True(goblin.Position.X >= 12f, $"it never got round the {hazard}: {goblin.Position}");
        Assert.Equal(goblin.MaxHealth, goblin.Health);
    }
}
