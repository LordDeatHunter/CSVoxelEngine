using System;
using System.Numerics;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The sandworm manager over a flat desert.</summary>
public sealed class SandwormManagerTests
{
    private const int Top = 64;
    private const float Dt = 1f / 60f;

    public SandwormManagerTests() => TestContent.EnsureLoaded();

    // Built once per biome: the worm never edits a block, and filling chunks cell by cell is the slow part
    private static readonly Lazy<ChunkManager> SharedDesert = new(() => Build(FlatSource(Biome.Desert, -5, 5)));
    private static readonly Lazy<ChunkManager> SharedForest = new(() => Build(FlatSource(Biome.Forest, -5, 5)));

    private static ChunkManager Desert(Biome biome = Biome.Desert) =>
        biome == Biome.Desert ? SharedDesert.Value : SharedForest.Value;

    private static FlatWorldSource FlatSource(Biome biome, int cxMin, int cxMax)
    {
        var desert = biome == Biome.Desert;
        return new FlatWorldSource(cxMin, cxMax, -5, 5, Top, Sand, biome, desert ? 0.8f : 0.1f, desert ? 0.1f : 0.8f);
    }

    private static ushort Sand => ContentRegistry.RequireBlock("sand").Id;

    private static ChunkManager Build(IWorldSource source) => FlatMap.Build(source, Top, Sand);

    private static SandwormManager NewManager(MobCaps? caps = null) =>
        new(EntityRegistry.Require(Sandworm.EntityName), caps);

    private static Vector3 Burrowed(float x, float z) => new(x, Top + 1 - SandwormConfig.BurrowDepthBlocks, z);

    private static DropManager NewDrops() => new();

    [Fact]
    public void OnlyOneWormLivesAtATime()
    {
        var manager = NewManager();
        Assert.NotNull(manager.Spawn(Burrowed(0, 0)));
        Assert.True(manager.HasLiving);
        Assert.Null(manager.Spawn(Burrowed(40, 0)));
    }

    [Fact]
    public void AKillRollsTheBossLootAndTheWormPlaysItsDeath()
    {
        var chunks = Desert();
        var manager = NewManager();
        var worm = manager.Spawn(Burrowed(0, 0))!;
        worm.Brain.SkipThump();
        var drops = NewDrops();

        worm.TakeDamage(worm.MaxHealth);
        manager.Update(Dt, chunks, drops, []);

        Assert.True(worm.IsDying);
        Assert.True(drops.Drops.Count > 0);
        Assert.False(manager.HasLiving);
    }
}
