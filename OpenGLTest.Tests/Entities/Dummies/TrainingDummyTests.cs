using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Audio;
using VoxelEngine.Commands;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Dummies;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Status;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Dummies;

/// <summary>
/// The training dummy: no blow, effect or command kills it, moves it or makes it despawn, every hit reports the whole
/// damage dealt, a striker gains and loses nothing by it, and it comes back from a save with its last number wherever it
/// stands.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TrainingDummyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
    private readonly List<World> _worlds = [];

    public TrainingDummyTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        foreach (var world in _worlds) world.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static EntityType Type => EntityRegistry.Require(TrainingDummy.EntityName);

    private static TrainingDummy Standing() =>
        new(Type, new Vector3(8.5f, 1f + DummyConfig.Height * 0.5f, 8.5f), 0f, spawnIn: false);

    private static MobStrikes Strikes() => new(null!, null!, new WorldSounds(null, serverMode: true), serverMode: true);

    private World NewWorld(ChunkSaveStore? store = null)
    {
        var world = new World(null!, null!, null!, null!, null!, null!, null, store);
        world.GetChunkManager().Headless = true;
        _worlds.Add(world);
        return world;
    }

    private static void RunUntil(World world, Func<bool> done, string what)
    {
        var sw = Stopwatch.StartNew();
        while (!done() && sw.Elapsed.TotalSeconds < 60)
        {
            world.Update(0.05, null);
            Thread.Sleep(1);
        }
        Assert.True(done(), what);
    }

    [Fact]
    public void NoBlowKillsItAndEachReportsItsWholeDamage()
    {
        var dummy = Standing();
        foreach (var damage in new[] { 1, dummy.MaxHealth, dummy.MaxHealth * 50 })
        {
            Assert.True(Strikes().StrikeMob(dummy, damage, dummy.Position - Vector3.UnitX));
            Assert.Equal(damage, dummy.LastHitDamage);
            Assert.False(dummy.IsDead || dummy.IsDying);
            Assert.Equal(dummy.MaxHealth, dummy.Health);
        }
        var shown = new List<int>();
        dummy.TakeUnshownHits(shown);
        Assert.Equal([1, dummy.MaxHealth, dummy.MaxHealth * 50], shown);
    }

    [Fact]
    public void AStatusEffectsTicksCountOnTheSignAndNeverKillIt()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var dummy = Standing();
        Assert.True(StatusEffects.Apply(dummy, "venom"));
        for (var i = 0; i < 60 * 20; i++) dummy.Update(1f / 60f, chunks);
        Assert.True(dummy.TotalDamage > 0, "the venom never ticked");
        Assert.True(dummy.Meter.Dps > 0f);
        Assert.False(dummy.IsDead);
    }

    [Fact]
    public void ABlowOnlyRocksItAndItComesToRestWhereItStood()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var dummy = Standing();
        for (var i = 0; i < 60; i++) dummy.Update(1f / 60f, chunks);
        var at = dummy.Position;
        for (var i = 0; i < 10; i++)
        {
            Strikes().StrikeMob(dummy, 30, dummy.Position - Vector3.UnitX, shoveSpeed: 40f);
            dummy.Nudge(new Vector3(0.5f, 0f, 0f), chunks);
            for (var t = 0; t < 30; t++) dummy.Update(1f / 60f, chunks);
        }
        Assert.Equal(at, dummy.Position);
    }

    [Fact]
    public void ItFallsWhenTheGroundUnderItGoesButWaitsOverGroundThatIsNotLoaded()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var raised = new TrainingDummy(Type, new Vector3(8.5f, 5f + DummyConfig.Height * 0.5f, 8.5f), 0f, spawnIn: false);
        var afar = new TrainingDummy(Type, new Vector3(900.5f, 40f, 8.5f), 0f, spawnIn: false);
        for (var i = 0; i < 180; i++)
        {
            raised.Update(1f / 60f, chunks);
            afar.Update(1f / 60f, chunks);
        }
        Assert.Equal(1f, raised.Feet.Y, 1);
        Assert.Equal(40f, afar.Position.Y);
    }

    [Fact]
    public void AStrikerGetsNoFightFromIt()
    {
        // Two hurt players, one of whom strikes a dummy all the while: both heal alike
        static int HealedWhile(Action<PlayerHealth>? strike)
        {
            var health = new PlayerHealth();
            health.TakeDamage(health.Max / 2);
            for (var i = 0; i < 60 * 30; i++)
            {
                if (i % 30 == 0) strike?.Invoke(health);
                health.UpdateRegen(1f / 60f, sprinting: false, immune: false);
            }
            return health.Health;
        }

        var dummy = Standing();
        Assert.Equal(HealedWhile(null),
            HealedWhile(striker => Strikes().StrikeMob(dummy, 10, dummy.Position - Vector3.UnitX, striker)));
    }

    [Fact]
    public void ItOutlivesDistanceTimeAndKillMobs()
    {
        var world = NewWorld();
        var dummy = world.Dummies.Spawn(new Vector3(6000.5f, 80f, 0.5f), 0f)!;
        for (var i = 0; i < 400; i++) world.Update(0.1, null);
        world.KillMobs(MobSelector.All);
        for (var i = 0; i < 20; i++) world.Update(0.1, null);
        Assert.Same(dummy, Assert.Single(world.Dummies.All));
        Assert.Contains(dummy, world.Mobs);
    }

    [Fact]
    public void AFieldOfDummiesTakesNoMobsRoom()
    {
        var world = NewWorld();
        for (var i = 0; i <= MobConfig.MobHardCap; i++) world.Dummies.Spawn(new Vector3(i * 2f, 80f, 0.5f), 0f);
        Assert.True(world.SpawnEntity("slime", new Vector3(0.5f, 90f, 20.5f)));
    }

    [Fact]
    public void ItComesBackFromASaveWithItsNumberEvenFarFromAnybody()
    {
        // The player stands high over nothing, so both sessions start at once, and no chunk near the dummy ever loads
        var seeding = new ChunkSaveStore(_dir);
        seeding.EnqueueFile(PlayerSaveCodec.FileName, PlayerSaveCodec.ToBytes(new PlayerSaveData { Position = [0f, 1e6f, 0f] }));
        Assert.True(seeding.Shutdown(TimeSpan.FromSeconds(10)));

        var first = NewWorld(new ChunkSaveStore(_dir));
        RunUntil(first, () => first.IsPlaying, "the first session never started");
        var at = new Vector3(5000.5f, 70f, -300.5f);
        var struck = first.Dummies.Spawn(at, 1.25f)!;
        first.Dummies.Spawn(at + new Vector3(4f, 0f, 0f), 0f);
        for (var i = 0; i < 4; i++)
        {
            struck.TakeDamage(35);
            for (var t = 0; t < 10; t++) first.Update(0.05, null);
        }
        var number = struck.Meter.Dps;
        Assert.True(number > 0f);
        Assert.True(first.SaveAndDispose());

        var second = NewWorld(new ChunkSaveStore(_dir));
        RunUntil(second, () => second.IsPlaying && second.Dummies.All.Count > 0, "the dummies never came back");
        second.Persistence.RestorePendingEntities(SaveConfig.EntityRestoreTimeoutSeconds + 1);
        Assert.Equal(2, second.Dummies.All.Count);
        var back = second.Dummies.All.Single(d => Vector3.Distance(d.Position, at) < 0.1f);
        Assert.Equal(number, back.Meter.Dps, 2);
        Assert.Equal(1.25f, back.Facing, 3);
        Assert.Equal(0f, second.Dummies.All.Single(d => d != back).Meter.Dps);
    }
}
