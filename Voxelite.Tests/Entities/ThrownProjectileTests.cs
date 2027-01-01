using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using Xunit;

namespace VoxelEngine.Tests.Entities;

public sealed class ThrownProjectileTests
{
    public ThrownProjectileTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ProjectileHitsSlimeInPathAndMissesBeyondWall()
    {
        var (chunks, _) = MeshTestWorld.WalledArea();
        var slimeType = EntityRegistry.Require("slime");
        var slime = new Slime(slimeType, new Vector3(3f, 0.5f, 0.5f));
        var projectile = new ThrownProjectile(1, new Vector3(0f, 0.5f, 0.5f), new Vector3(20f, 2f, 0f), 2f, 1f);
        var alive = true;
        Mob? hit = null;
        for (var i = 0; i < 120 && alive && hit == null; i++)
            alive = projectile.Update(1f / 60f, chunks, [slime], out hit);
        Assert.NotNull(hit);
        Assert.Same(slime, hit);

        var wallChunks = MeshTestWorld.WalledArea().Manager;
        wallChunks.Chunks[Vector3.Zero].SetBlockRaw(2, 0, 0,
            ContentRegistry.RequireBlock("stone").Id, 0);
        var blocked = new ThrownProjectile(1, new Vector3(0f, 0.5f, 0.5f), new Vector3(20f, 2f, 0f), 2f, 1f);
        var far = new Slime(slimeType, new Vector3(5f, 0.5f, 0.5f));
        Mob? wallHit = null;
        var wallAlive = true;
        for (var i = 0; i < 120 && wallAlive && wallHit == null; i++)
            wallAlive = blocked.Update(1f / 60f, wallChunks, [far], out wallHit);
        Assert.Null(wallHit);
        Assert.False(wallAlive);
    }
}
