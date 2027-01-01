using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Explosives;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Saves;

/// <summary>What is in flight when a world saves (<see cref="InFlightSaves"/>).</summary>
public sealed class InFlightSavesTests
{
    public InFlightSavesTests() => TestContent.EnsureLoaded();

    // Nothing thrown and no tree falling: only the cubes are in flight
    private static InFlightSaves Over(ExplosionManager explosions, FallingBlockManager falling) =>
        new(explosions, falling, [], []);

    [Fact]
    public void APrimedBlockAndAFallingCubeResumeWhereTheSaveLeftThem()
    {
        var sand = TerrainGenerator.SandBlock;
        var explosions = new ExplosionManager();
        var falling = new FallingBlockManager();
        explosions.Prime(new Vector3(3f, 6f, 3f), TestExplosives.Block, 4f);
        var cube = falling.Spawn(new Vector3(9f, 8f, 9f), sand);
        cube.MirrorSetState(cube.Position, new Vector3(0f, -3f, 1f));
        var primed = explosions.Primed[0];
        primed.AnimateMirror(1.5f, null);

        var data = new EntitySaveData();
        Over(explosions, falling).Capture(data);
        var reloaded = EntitySaveCodec.TryParse(EntitySaveCodec.ToBytes(data))!;

        var explosionsBack = new ExplosionManager();
        var fallingBack = new FallingBlockManager();
        var restore = Over(explosionsBack, fallingBack);
        restore.Load(reloaded);
        Assert.True(restore.HasPending);

        // Nothing comes back over an unloaded chunk; once it is there, both resume
        Assert.Equal(0, restore.RestorePending(new ChunkManager(null!), expired: false));
        Assert.Empty(explosionsBack.Primed);
        var ground = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        Assert.Equal(0, restore.RestorePending(ground, expired: false));
        Assert.False(restore.HasPending);

        var blockRestored = Assert.Single(explosionsBack.Primed);
        Assert.Equal(TestExplosives.Block, blockRestored.BlockId);
        Assert.Equal(primed.Position, blockRestored.Position);
        Assert.Equal(primed.FuseDuration, blockRestored.FuseDuration);
        Assert.Equal(primed.FuseRemaining, blockRestored.FuseRemaining, 4);
        Assert.Equal(primed.Velocity, blockRestored.Velocity);
        Assert.Equal((primed.Charge.Radius, primed.Charge.Damage), (blockRestored.Charge.Radius, blockRestored.Charge.Damage));
        var cubeRestored = Assert.Single(fallingBack.Falling);
        Assert.Equal(sand, cubeRestored.BlockId);
        Assert.Equal(cube.Position, cubeRestored.Position);
        Assert.Equal(cube.Velocity, cubeRestored.Velocity);
    }

    [Fact]
    public void ABlockThatIsGoneOrNoExplosiveAnyMoreIsLeftOutAndALitStickIsSavedAsADrop()
    {
        var dynamite = ContentRegistry.RequireItem("dynamite");
        var explosions = new ExplosionManager();
        explosions.Throw(new LitStick(dynamite.Id, dynamite.Explosive!, new Vector3(3f, 6f, 3f), Vector3.UnitX, 2f));
        var data = new EntitySaveData();
        Over(explosions, new FallingBlockManager()).Capture(data);
        Assert.Equal(SaveNames.NameOf(dynamite.Id), Assert.Single(data.Drops!).Item);

        // A world saved while TNT still burned in it
        data.PrimedBlocks =
        [
            new EntitySaveData.PrimedBlockData { Block = "block/tnt", Position = [4f, 6f, 4f], Fuse = 4f, FuseLeft = 2f },
            new EntitySaveData.PrimedBlockData { Block = "block/stone", Position = [4f, 6f, 4f], Fuse = 4f, FuseLeft = 2f },
        ];
        var restore = Over(explosions, new FallingBlockManager());
        restore.Load(data);
        var ground = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        Assert.Equal(2, restore.RestorePending(ground, expired: false));
        Assert.Empty(explosions.Primed);
        // A stack of the block is a stack of what replaced it
        Assert.True(SaveNames.TryResolve("block/tnt", out var now));
        Assert.Equal(dynamite.Id, now);
    }
}
