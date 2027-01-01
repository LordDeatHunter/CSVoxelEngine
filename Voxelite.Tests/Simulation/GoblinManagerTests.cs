using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

public sealed class GoblinManagerTests
{
    public GoblinManagerTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static GoblinManager Manager() => new(EntityRegistry.Require("goblin"));

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    // A goblin body center standing on the stone floor (feet at y = 1).
    private static Vector3 GroundBody(float x, float z) => new(x, 1f + Goblin.Height * 0.5f, z);

    // A player standing on the stone floor at (x, z).
    private static Camera StandingPlayer(float x, float z)
    {
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(x, 1f + Camera.EyeHeight, z), yaw: 0f, pitch: 0f);
        return camera;
    }

    [Fact]
    public void LivingCapAndDespawnRadiusApply()
    {
        var drops = new DropManager();
        var interval = MobConfig.GoblinSpawnIntervalSeconds + 0.01f;

        // Below the cap the spawn ring places a goblin on dry ground around the player.
        var surface = MobTestWorld.Surface();
        var high = new Camera(null, null);
        high.TestTeleport(new Vector3(0.5f, 100f, 0.5f), yaw: 0f, pitch: 0f);
        var spawning = Manager();
        for (var attempt = 0; attempt < 40 && spawning.Goblins.Count == 0; attempt++)
            spawning.Update(interval, surface, drops, high, night: 1f);

        // One ring spawn rolls a pack of up to GoblinPackMaxSize goblins: the leader stands in
        // the ring, its mates within GoblinPackSpawnRadiusBlocks of it, all on dry ground
        Assert.NotEmpty(spawning.Goblins);
        Assert.True(spawning.Goblins.Count <= MobConfig.GoblinPackMaxSize);
        var spawned = spawning.Goblins[0].Position;
        foreach (var goblin in spawning.Goblins)
        {
            var at = goblin.Position;
            if (goblin == spawning.Goblins[0])
            {
                var ring = MathF.Sqrt((at.X - 0.5f) * (at.X - 0.5f) + (at.Z - 0.5f) * (at.Z - 0.5f));
                Assert.InRange(ring, MobConfig.GoblinSpawnMinRadiusBlocks - 2f,
                    MobConfig.GoblinSpawnMaxRadiusBlocks + 2f);
            }
            else
            {
                var fromLeader = MathF.Sqrt((at.X - spawned.X) * (at.X - spawned.X)
                                            + (at.Z - spawned.Z) * (at.Z - spawned.Z));
                Assert.True(fromLeader <= MobConfig.GoblinPackSpawnRadiusBlocks + 2f,
                    $"a pack mate spawned {fromLeader:0.0} blocks from the leader");
            }

            var feetCell = (int)MathF.Floor(at.Y - Goblin.Height * 0.5f) - 1;
            Assert.True(BlockType.IsSolid(surface.GetBlockGlobal(
                (int)MathF.Floor(at.X), feetCell, (int)MathF.Floor(at.Z))));
        }

        // At the natural cap the ring spawns nothing more.
        var capped = Manager();
        for (var i = 0; i < MobConfig.MobNaturalCap; i++)
            capped.Spawn(new Vector3(0.5f, 1f + Goblin.Height * 0.5f, 0.5f), ammo: 0);
        capped.Update(interval, surface, drops, high);
        Assert.Equal(MobConfig.MobNaturalCap, capped.Goblins.Count);

        // Beyond the despawn radius a goblin is culled, inside it stays.
        var floor = StoneFloor();
        var camera = StandingPlayer(0.5f, 0.5f);
        var culling = Manager();
        var far = culling.Spawn(GroundBody(MobConfig.GoblinDespawnRadiusBlocks + 4f, 0.5f), ammo: 0);
        var near = culling.Spawn(GroundBody(MobConfig.GoblinDespawnRadiusBlocks - 4f, 0.5f), ammo: 0);
        culling.Update(Dt, floor, drops, camera);
        Assert.True(far!.IsDying);
        Assert.False(near!.IsDying);
        Assert.Contains(near, culling.Goblins);
    }
}
