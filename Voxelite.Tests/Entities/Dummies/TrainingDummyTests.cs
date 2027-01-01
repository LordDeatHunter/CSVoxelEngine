using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using VoxelEngine.Saves;
using Xunit;

namespace VoxelEngine.Tests.Entities.Dummies;

/// <summary>The training dummy.</summary>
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
