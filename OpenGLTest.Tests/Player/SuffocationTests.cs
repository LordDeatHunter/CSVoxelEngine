using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>
/// A head stuck in a block smothers a player and a mob alike, tick by tick; what a body passes through (leaves, a cobweb,
/// water) never does, and neither does a brush shorter than one tick.
/// </summary>
public sealed class SuffocationTests
{
    private const float Dt = 1f / 60f;

    public SuffocationTests() => TestContent.EnsureLoaded();

    private static ChunkManager FloorWith(string block, int x, int y, int z)
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        chunks.Chunks[Vector3.Zero].SetBlockRaw(x, y, z, ContentRegistry.RequireBlock(block).Id, 0);
        return chunks;
    }

    [Theory]
    [InlineData("stone", true)]
    [InlineData("sand", true)]
    [InlineData("oak_leaves", false)]
    [InlineData("cobweb", false)]
    [InlineData("water", false)]
    public void OnlyABlockThatStopsABodySmothersAHead(string block, bool stuck)
    {
        var chunks = FloorWith(block, 4, 2, 4);
        Assert.Equal(stuck, BodyCollision.HeadStuck(new Vector3(4.5f, 2.6f, 4.5f), chunks));
        Assert.False(BodyCollision.HeadStuck(new Vector3(6.5f, 2.6f, 4.5f), chunks));
    }

    [Fact]
    public void AStuckPlayerLosesHealthUntilDeadAndArmorDoesNotHelp()
    {
        var health = new PlayerHealth();
        for (var t = 0f; t < 60f && !health.IsDead; t += Dt) health.UpdateSuffocation(Dt, headStuck: true, immune: false);
        Assert.True(health.IsDead);
        Assert.Equal(DamageSource.Suffocation, health.LastSource);
        Assert.True(ArmorRules.Bypasses(DamageSource.Suffocation));
    }

    [Fact]
    public void ABrushOrAnImmunePlayerTakesNothing()
    {
        var health = new PlayerHealth();
        for (var i = 0; i < 20; i++)
        {
            health.UpdateSuffocation(PlayerConfig.SuffocationTickSeconds * 0.8f, headStuck: true, immune: false);
            health.UpdateSuffocation(Dt, headStuck: false, immune: false);
        }
        health.UpdateSuffocation(10f, headStuck: true, immune: true);
        Assert.Equal(health.Max, health.Health);
    }

    [Fact]
    public void AMobWithItsHeadInStoneSmothersAndOneInLeavesDoesNot()
    {
        Assert.True(LostHealthIn("stone"));
        Assert.False(LostHealthIn("oak_leaves"));
    }

    private static bool LostHealthIn(string block)
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var goblin = new GoblinManager(EntityRegistry.Require("goblin"))
            .Spawn(new Vector3(4.5f, 1.05f + Goblin.Height * 0.5f, 4.5f), ammo: 0)!;
        var head = goblin.SightOrigin.Floor();
        chunks.Chunks[Vector3.Zero].SetBlockRaw((int)head.X, (int)head.Y, (int)head.Z, ContentRegistry.RequireBlock(block).Id, 0);
        var before = goblin.Health;
        for (var t = 0f; t < 3f * MobConfig.MobSuffocationTickSeconds; t += Dt) goblin.UpdateHazards(Dt, chunks);
        return goblin.Health < before;
    }
}
