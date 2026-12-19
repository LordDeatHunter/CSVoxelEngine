using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// Fish at the edge of a pond, driven headless: a pond deep on one side that rises to a one-block-deep shelf and a dry
/// shore. A fish never strands itself on the shelf, one that finds itself there swims back to the deep water unharmed,
/// and one beached on the shore flops back into the water.
/// </summary>
public sealed class FishShallowsTests
{
    public FishShallowsTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    // The pond: stone floor at y = 0, water from y = 1 to WaterTop. Columns x >= ShelfX are a shelf of stone up to
    // WaterTop - 1 (one water cell over it), columns x >= ShoreX are dry stone up to WaterTop + 1, and a stone rim
    // closes the other sides.
    private const int WaterTop = 5;
    private const int ShelfX = 9;
    private const int ShoreX = 13;

    private static ChunkManager Pond()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var chunk = chunks.Chunks[Vector3.Zero];
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var water = ContentRegistry.RequireBlock("water").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var rim = x == 0 || z == 0 || z == Chunk.Size - 1 || x >= ShoreX;
            var bed = rim ? WaterTop + 1 : x >= ShelfX ? WaterTop - 1 : 0;
            for (var y = 1; y <= WaterTop + 1; y++)
            {
                if (y <= bed) chunk.SetBlockRaw(x, y, z, stone, 0);
                else if (y <= WaterTop) chunk.SetBlockRaw(x, y, z, water, 0);
            }
        }
        return chunks;
    }

    private static WildlifeManager NewManager() =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static Fish SpawnFish(WildlifeManager manager, WildlifeKind kind, Vector3 center) =>
        (Fish)manager.Spawn(WildlifeSpecies.NameOf(kind), center, spawnIn: false)!;

    private static StubTarget PlayerAt(float x, float y, float z) =>
        new(new Vector3(x, y, z)) { Effects = new StatusEffectSet() };

    // Runs the world for seconds, calling watch after every frame
    private static void Run(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float seconds,
        Action watch)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets);
            watch();
        }
    }

    private static bool OverDeepWater(Fish fish) => fish.Position.X < ShelfX && !fish.IsBeached;

    [Theory]
    [InlineData(WildlifeKind.Cod)]
    [InlineData(WildlifeKind.Salmon)]
    public void AFishOnAShallowShelfSwimsBackToDeepWaterUnharmed(WildlifeKind kind)
    {
        var chunks = Pond();
        var manager = NewManager();
        var fish = SpawnFish(manager, kind, new Vector3(ShelfX + 2.5f, WaterTop + 0.45f, 8.5f));
        var start = fish.Health;
        var bystander = PlayerAt(60f, WaterTop, 60f);

        var backAt = -1f;
        var t = 0f;
        Run(manager, chunks, [bystander], 10f, () =>
        {
            t += Dt;
            if (backAt < 0f && OverDeepWater(fish)) backAt = t;
        });

        Assert.True(backAt >= 0f, "a fish on a one-deep shelf never made it back to deep water");
        Assert.True(OverDeepWater(fish), "a fish swam back onto the shelf");
        Assert.Equal(start, fish.Health);
        Assert.False(fish.IsDying);
    }

    [Fact]
    public void AFishFleeingTowardTheShallowsStopsAtTheirEdgeInsteadOfStranding()
    {
        var chunks = Pond();
        var manager = NewManager();
        var fish = SpawnFish(manager, WildlifeKind.Cod, new Vector3(5.5f, 3f, 8.5f));
        var start = fish.Health;
        // A swimmer at the deep end chases it toward the shelf
        var threat = new StubTarget(new Vector3(1.5f, 3.5f, 8.5f)) { IsInWater = true, Effects = new StatusEffectSet() };

        var stranded = false;
        Run(manager, chunks, [threat], 12f, () => stranded |= !OverDeepWater(fish));
        Assert.False(stranded, "a fleeing fish swam onto the one-deep shelf or out of the water");

        Run(manager, chunks, [PlayerAt(60f, WaterTop, 60f)], 6f, () => stranded |= !OverDeepWater(fish));
        Assert.False(stranded, "a calm fish wandered onto the shelf");
        Assert.Equal(start, fish.Health);
    }

    [Fact]
    public void AFishBeachedOnTheShoreFlopsBackIntoTheWater()
    {
        var chunks = Pond();
        var manager = NewManager();
        // On the dry shore, two blocks from the shelf's water
        var fish = SpawnFish(manager, WildlifeKind.Cod, new Vector3(ShoreX + 1.5f, WaterTop + 2.3f, 8.5f));
        var bystander = PlayerAt(60f, WaterTop, 60f);

        var back = false;
        Run(manager, chunks, [bystander], 30f, () => back |= OverDeepWater(fish));

        Assert.True(back, "a beached fish never flopped back to deep water");
        Assert.False(fish.IsDead);
    }

    [Fact]
    public void AFishInDeepWaterStaysHealthy()
    {
        var chunks = MobTestWorld.Pool(10);
        var manager = NewManager();
        var fish = new[] { WildlifeKind.Cod, WildlifeKind.Salmon, WildlifeKind.Tuna }
            .Select(kind => SpawnFish(manager, kind, new Vector3(8f, 5f, 8f))).ToArray();
        var bystander = PlayerAt(40f, 5f, 40f);

        Run(manager, chunks, [bystander], 40f, () => { });

        Assert.All(fish, f => Assert.Equal(f.MaxHealth, f.Health));
    }
}
