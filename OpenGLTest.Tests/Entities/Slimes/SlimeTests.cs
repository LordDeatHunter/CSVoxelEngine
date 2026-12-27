using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.Entities.Slimes;

public sealed class SlimeTests
{
    public SlimeTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static SlimeManager Manager() => new(EntityRegistry.Require("slime"));

    private static Vector3 GroundBody(float x, float z) => new(x, 1f + Slime.HalfExtent, z);

    [Fact]
    public void KillingASlimeDropsSlimeballs()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        var drops = new DropManager();
        var manager = Manager();
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(100f, 1.62f, 100f), yaw: 0f, pitch: 0f);

        var slime = manager.Spawn(GroundBody(8.5f, 8.5f));
        slime.TakeDamage(1000);
        manager.Update(Dt, chunks, drops, camera);

        // The loot drops at once; the corpse plays its pop and is then removed.
        Assert.True(slime.IsDying);
        Assert.Equal(0, manager.LivingCount);
        manager.Update(slime.DeathSeconds + 0.1f, chunks, drops, camera);
        Assert.Empty(manager.Slimes);
        var slimeball = ContentRegistry.Require("item/slimeball");
        Assert.Contains(drops.Drops, drop => drop.BlockId == slimeball);
    }

    [Fact]
    public void KnockbackCannotPushThePlayerThroughAWall()
    {
        var chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        for (var y = 1; y <= 2; y++)
            chunks.Chunks[Vector3.Zero].SetBlockRaw(4, y, 8, ContentRegistry.RequireBlock("stone").Id, 0);
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(3.2f, 1f + Camera.EyeHeight, 8.5f), yaw: 0f, pitch: 0f);
        var keys = new ScriptedKeyboard();

        camera.AddKnockback(new Vector3(1f, 0f, 0f), 12f, 0f);
        for (var i = 0; i < 30; i++)
            camera.Update(Dt, keys, chunks);

        Assert.True(camera.Position.X < 3.8f, $"slid into the wall: {camera.Position.X}");
    }
}
