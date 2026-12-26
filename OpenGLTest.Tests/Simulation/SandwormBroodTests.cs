using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// What the sandworm leaves on the sand: the giant scarabs it calls (<see cref="ScarabBrood"/>) come out of open sand only,
/// no more of them while the last ones live, drop nothing and dig in once the worm is gone, by day as by night; its
/// quicksand (<see cref="SandwormQuicksand"/>) slows who stands in it, for as long as it lies there.
/// </summary>
public sealed class SandwormBroodTests
{
    private const int Top = 64;
    private const float Dt = 1f / 60f;

    private readonly WildlifeManager _wildlife;

    public SandwormBroodTests()
    {
        TestContent.EnsureLoaded();
        _wildlife = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require));
    }

    // Built once: only the walled mound's test writes to its own
    private static readonly Lazy<ChunkManager> SharedDesert = new(BuildDesert);

    private static ChunkManager BuildDesert()
    {
        var sand = ContentRegistry.RequireBlock("sand").Id;
        return FlatMap.Build(new FlatWorldSource(-5, 5, -5, 5, Top, sand, Biome.Desert, 0.8f, 0.1f), Top, sand);
    }

    private ScarabBrood NewBrood() => new() { Summon = _wildlife.SummonScarab };

    private static readonly Vector3 Center = new(8f, Top + 1f, 8f);

    [Fact]
    public void NoMoreAreCalledUntilHardlyAnyOfTheLastLive()
    {
        var chunks = SharedDesert.Value;
        var brood = NewBrood();
        Assert.True(brood.CanCall);
        brood.Call(Center, 0.4f, chunks);
        Assert.Equal(SandwormConfig.CallScarabs, _wildlife.Mobs.Count);
        Assert.All(_wildlife.Mobs, m => Assert.True(Assert.IsType<GiantScarab>(m).IsSummoned));
        Assert.All(_wildlife.Mobs, m => Assert.Equal(Top + 1f, m.Feet.Y, 1));
        Assert.False(brood.CanCall);

        foreach (var scarab in _wildlife.Mobs.Skip(SandwormConfig.CallLeftOver)) scarab.TakeDamage(scarab.Health);
        Assert.True(brood.CanCall);
    }

    [Fact]
    public void AMoundUnderAWallStaysShut()
    {
        var chunks = BuildDesert();
        var mound = ScarabMounds.At(Center, 0.4f, 0);
        var (x, y, z) = mound.BlockCell();
        chunks.Chunks[VoxelCoordsOf(x, y, z)].SetBlockRaw(Local(x), Local(y), Local(z), ContentRegistry.RequireBlock("stone").Id, 0);
        NewBrood().Call(Center, 0.4f, chunks);
        Assert.Equal(SandwormConfig.CallScarabs - 1, _wildlife.Mobs.Count);
    }

    private static int Local(int cell) => ((cell % Chunk.Size) + Chunk.Size) % Chunk.Size;

    private static Vector3 VoxelCoordsOf(int x, int y, int z) => new(
        MathF.Floor(x / (float)Chunk.Size), MathF.Floor(y / (float)Chunk.Size), MathF.Floor(z / (float)Chunk.Size));

    [Fact]
    public void TheyStayByDayAndDigInOnceTheirWormIsGone()
    {
        var chunks = SharedDesert.Value;
        var brood = NewBrood();
        brood.Call(Center, 0.4f, chunks);
        var watcher = new StubTarget(StubTarget.EyeAt(Center)) { IsFlying = true };
        List<IMobTarget> targets = [watcher];
        void Pass(float seconds)
        {
            var drops = new DropManager();
            for (var t = 0f; t < seconds; t += Dt) _wildlife.Update(Dt, chunks, drops, targets, night: 0f);
            Assert.Empty(drops.Drops);
        }

        Pass(6f);
        Assert.Equal(SandwormConfig.CallScarabs, _wildlife.Mobs.Count(m => m is GiantScarab { IsSummoned: true, IsDying: false }));
        brood.Dismiss();
        Pass(8f);
        Assert.DoesNotContain(_wildlife.Mobs, m => m is GiantScarab { IsSummoned: true, IsDying: false });
    }

    [Fact]
    public void AKilledOneDropsNothing()
    {
        var chunks = SharedDesert.Value;
        NewBrood().Call(Center, 0.4f, chunks);
        var drops = new DropManager();
        foreach (var scarab in _wildlife.Mobs) scarab.TakeDamage(scarab.Health);
        for (var t = 0f; t < 1f; t += Dt) _wildlife.Update(Dt, chunks, drops, [], night: 1f);
        Assert.All(_wildlife.Mobs, m => Assert.True(m.IsDying));
        Assert.Empty(drops.Drops);
    }

    [Fact]
    public void TheWormsDeathSendsItsBroodAway()
    {
        var chunks = SharedDesert.Value;
        var worms = new SandwormManager(EntityRegistry.Require(Sandworm.EntityName)) { SummonScarab = _wildlife.SummonScarab };
        var worm = worms.Spawn(new Vector3(0f, Top + 1 - SandwormConfig.BurrowDepthBlocks, 0f))!;
        worm.Brain.SkipThump();
        worm.Brain.Order(SandwormPhase.Call);
        List<IMobTarget> targets = [new StubTarget(StubTarget.EyeAt(Center))];
        var drops = new DropManager();
        for (var t = 0f; t < 8f && _wildlife.Mobs.Count == 0; t += Dt) worms.Update(Dt, chunks, drops, targets);
        Assert.NotEmpty(_wildlife.Mobs);

        worm.TakeDamage(worm.Health);
        for (var t = 0f; t < 0.5f; t += Dt) worms.Update(Dt, chunks, drops, targets);
        for (var t = 0f; t < 8f; t += Dt) _wildlife.Update(Dt, chunks, drops, [new StubTarget(StubTarget.EyeAt(Center)) { IsFlying = true }], night: 1f);
        Assert.DoesNotContain(_wildlife.Mobs, m => m is GiantScarab { IsSummoned: true, IsDying: false });
    }

    [Fact]
    public void QuicksandSlowsWhoStandsInItUntilItSoaksIn()
    {
        var sand = new SandwormQuicksand();
        sand.Add(Center);
        var slow = StatusEffectRegistry.Require(SandwormQuicksand.SlowEffect);
        StubTarget At(Vector3 feet, bool grounded = true) =>
            new(StubTarget.EyeAt(feet)) { Effects = new StatusEffectSet(), IsGrounded = grounded };
        var wading = At(Center);
        var beside = At(Center + new Vector3(SandwormConfig.QuicksandRadius + 1f, 0f, 0f));
        var jumping = At(Center, grounded: false);
        List<IMobTarget> all = [wading, beside, jumping];
        sand.Drag(Dt, all);
        Assert.True(wading.Effects!.IsActive(slow));
        Assert.False(beside.Effects!.IsActive(slow));
        Assert.False(jumping.Effects!.IsActive(slow));

        sand.Age(SandwormConfig.QuicksandSeconds + Dt);
        Assert.Empty(sand.Pools);
    }

    [Fact]
    public void AGlobLeavesAPoolWhereItWasMeantToLand()
    {
        var chunks = SharedDesert.Value;
        var worms = new SandwormManager(EntityRegistry.Require(Sandworm.EntityName));
        var worm = worms.Spawn(new Vector3(0f, Top + 1 - SandwormConfig.BurrowDepthBlocks, 0f))!;
        worm.Brain.SkipThump();
        worm.Brain.Order(SandwormPhase.Quicksand);
        var target = new StubTarget(StubTarget.EyeAt(new Vector3(0f, Top + 1f, 20f)));
        var spot = Vector3.Zero;
        var drops = new DropManager();
        for (var t = 0f; t < 8f && worms.Quicksand.Count == 0; t += Dt)
        {
            worms.Update(Dt, chunks, drops, [target]);
            if (worm.Phase != SandwormPhase.Quicksand) continue;
            spot = worm.SurfacePoint;
            // It steps aside, so the glob goes by it
            target.Eye = StubTarget.EyeAt(new Vector3(8f, Top + 1f, 20f));
        }
        var pool = Assert.Single(worms.Quicksand);
        Assert.True(Vector3.Distance(pool.Center, spot) < 1f, $"the pool lies at {pool.Center}, not {spot}");
    }
}
