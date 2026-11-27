using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Saves;

/// <summary>
/// What is in flight when a world saves (<see cref="InFlightSaves"/>): a primed TNT cube resumes the fuse it had left and
/// a falling cube its fall, each once its chunk is loaded, and an entry whose chunk never loads is dropped at the restore
/// timeout.
/// </summary>
[Collection("Worldgen seed")]
public sealed class InFlightSavesTests : IDisposable
{
    private readonly World _world;

    public InFlightSavesTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: true);
    }

    public void Dispose() => _world.SaveAndDispose();

    [Fact]
    public void PrimedTntAndAFallingCubeResumeWhereTheSaveLeftThem()
    {
        var tntId = ContentRegistry.RequireBlock("tnt").Id;
        var sand = TerrainGenerator.SandBlock;
        var tnt = new TntManager();
        var falling = new FallingBlockManager();
        tnt.Spawn(new Vector3(3f, 6f, 3f), tntId, 4f);
        var cube = falling.Spawn(new Vector3(9f, 8f, 9f), sand);
        cube.MirrorSetState(cube.Position, new Vector3(0f, -3f, 1f));
        var primed = tnt.Primed[0];
        primed.AnimateMirror(1.5f, null);

        var data = new EntitySaveData();
        new InFlightSaves(_world, tnt, falling).Capture(data);
        var reloaded = EntitySaveCodec.TryParse(EntitySaveCodec.ToBytes(data))!;

        var tntBack = new TntManager();
        var fallingBack = new FallingBlockManager();
        var restore = new InFlightSaves(_world, tntBack, fallingBack);
        restore.Load(reloaded);
        Assert.True(restore.HasPending);

        // Nothing comes back over an unloaded chunk; once it is there, both resume
        Assert.Equal(0, restore.RestorePending(new ChunkManager(null!), expired: false));
        Assert.Empty(tntBack.Primed);
        var ground = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        Assert.Equal(0, restore.RestorePending(ground, expired: false));
        Assert.False(restore.HasPending);

        var tntRestored = Assert.Single(tntBack.Primed);
        Assert.Equal(tntId, tntRestored.BlockId);
        Assert.Equal(primed.Position, tntRestored.Position);
        Assert.Equal(primed.FuseDuration, tntRestored.FuseDuration);
        Assert.Equal(primed.FuseRemaining, tntRestored.FuseRemaining, 4);
        Assert.Equal(primed.Velocity, tntRestored.Velocity);
        var cubeRestored = Assert.Single(fallingBack.Falling);
        Assert.Equal(sand, cubeRestored.BlockId);
        Assert.Equal(cube.Position, cubeRestored.Position);
        Assert.Equal(cube.Velocity, cubeRestored.Velocity);
    }

    [Fact]
    public void ACubeWhoseChunkNeverLoadsIsDroppedAtTheTimeout()
    {
        var tnt = new TntManager();
        tnt.Spawn(new Vector3(3f, 6f, 3f), ContentRegistry.RequireBlock("tnt").Id, 4f);
        var data = new EntitySaveData();
        new InFlightSaves(_world, tnt, new FallingBlockManager()).Capture(data);

        var restore = new InFlightSaves(_world, new TntManager(), new FallingBlockManager());
        restore.Load(data);
        Assert.Equal(1, restore.RestorePending(new ChunkManager(null!), expired: true));
        Assert.False(restore.HasPending);
    }
}
