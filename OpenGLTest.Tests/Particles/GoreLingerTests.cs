using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using System;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Particles;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Particles;

/// <summary>
/// A dead mob's blood stays (<see cref="BlockDebrisSystem.Gore"/> with a linger, <see cref="GroundDust.DeathPoof"/>):
/// its droplets lie where they land as flat stains well past the corpse, then fade, while a plain droplet fades as
/// soon as it lands; a mob without blood leaves none.
/// </summary>
public sealed class GoreLingerTests
{
    public GoreLingerTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;
    private static readonly Vector3 Red = new(0.7f, 0.05f, 0.05f);

    private static ChunkManager Floor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    private static float SecondsUntilEmpty(BlockDebrisSystem system, ChunkManager chunks, float limit)
    {
        var elapsed = 0f;
        while (system.Debris.Count > 0 && elapsed < limit)
        {
            system.Update(Dt, chunks);
            elapsed += Dt;
        }
        return elapsed;
    }

    [Fact]
    public void LingeringBloodOutlastsAPlainSpurtByItsLingerThenFades()
    {
        var chunks = Floor();
        var origin = new Vector3(8.5f, 1.6f, 8.5f);
        const float linger = 4f;
        var plain = new BlockDebrisSystem();
        var staying = new BlockDebrisSystem();
        plain.Gore(origin, Vector3.UnitX, Red, 8, 2f, 0.06f, new Random(3));
        staying.Gore(origin, Vector3.UnitX, Red, 8, 2f, 0.06f, new Random(3), linger);

        var plainGone = SecondsUntilEmpty(plain, chunks, 30f);
        for (var t = 0f; t < plainGone; t += Dt)
            staying.Update(Dt, chunks);
        // Every droplet is still there, lying flat where it landed
        Assert.Equal(8, staying.Debris.Count);
        Assert.All(staying.Debris, drop => Assert.True(drop.IsLanded && drop.Rests && drop.Flat > 0.99f));
        Assert.All(staying.Debris, drop => Assert.Equal(1f, drop.Alpha, 3));

        var stayingGone = plainGone + SecondsUntilEmpty(staying, chunks, 60f);
        Assert.True(stayingGone > plainGone + linger * (1f - JuiceConfig.GoreLingerJitter) - 0.5f,
            $"plain {plainGone}, lingering {stayingGone}");
        Assert.Empty(staying.Debris);
    }

    [Fact]
    public void ARestingDropletLiesFlatOnTheGroundAndAFlyingOneIsACube()
    {
        var chunks = Floor();
        var system = new BlockDebrisSystem();
        system.Gore(new Vector3(8.5f, 1.6f, 8.5f), Vector3.UnitX, Red, 1, 2f, 0.08f, new Random(5), 5f);
        var drop = system.Debris[0];
        Vector3 Extent(Matrix4x4 m) => new(Vector3.TransformNormal(Vector3.UnitX, m).Length(),
            Vector3.TransformNormal(Vector3.UnitY, m).Length(), Vector3.TransformNormal(Vector3.UnitZ, m).Length());

        var flying = Extent(drop.ModelMatrix);
        Assert.Equal(flying.X, flying.Y, 4);

        for (var i = 0; i < 180; i++) system.Update(Dt, chunks);
        Assert.True(drop.IsLanded);
        var resting = drop.ModelMatrix;
        var lying = Extent(resting);
        Assert.True(lying.Y < flying.Y * 0.5f && lying.X > flying.X * 1.5f);
        // It lies on the floor (top at y = 1), not hovering at its flying height or sunk into the stone
        Assert.InRange(resting.Translation.Y - lying.Y * 0.5f, 0.98f, 1.03f);
    }

    [Fact]
    public void ACorpseLeavesItsBloodBehindHoweverItDiedAndABloodlessOneLeavesNone()
    {
        var chunks = Floor();
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(8.5f, 1f + Camera.EyeHeight, 2.5f), yaw: 0f, pitch: 0f);
        var debris = new BlockDebrisSystem();
        var goblins = new GoblinManager(EntityRegistry.Require("goblin"));
        var goblin = goblins.Spawn(new Vector3(8.5f, 1f + Goblin.Height * 0.5f, 8.5f))!;
        Assert.NotNull(goblin.Type.BloodColor);
        goblin.TakeDamage(goblin.MaxHealth);
        for (var i = 0; i < 240 && goblins.Goblins.Count > 0; i++)
            goblins.Update(Dt, chunks, new DropManager(), camera, debris);
        Assert.Empty(goblins.Goblins);
        Assert.Contains(debris.Debris, drop => drop.Rests);

        // Well after the corpse and its poof are gone the blood is still on the ground
        for (var t = 0f; t < goblin.DeathSeconds + ParticleConfig.BlockDebrisLifetime * 1.5f; t += Dt)
            debris.Update(Dt, chunks);
        Assert.NotEmpty(debris.Debris);
        Assert.All(debris.Debris, drop => Assert.True(drop.Rests && drop.IsLanded));

        // Bones do not bleed: a skeleton's corpse goes with its poof alone
        var skeleton = new Skeleton(EntityRegistry.Require(Skeleton.EntityName), new Vector3(8.5f, 2f, 8.5f), spawnIn: false);
        Assert.Null(skeleton.Type.BloodColor);
        var dry = new BlockDebrisSystem();
        GroundDust.DeathPoof(skeleton, dry);
        Assert.DoesNotContain(dry.Debris, drop => drop.Rests);
    }

    // A small body bleeds its share: fewer and smaller droplets the shorter it is, a full-sized one all of them,
    // and even the tiniest still one
    [Fact]
    public void ASmallerBodyShedsLessGoreAndNeverNone()
    {
        const int Full = 16;
        var tall = JuiceConfig.GoreFullBodyHeight;
        Assert.Equal(Full, GoreAmount.Count(Full, tall));
        Assert.Equal(Full, GoreAmount.Count(Full, tall * 3f));
        Assert.Equal(1f, GoreAmount.Size(1f, tall * 3f));

        var previousCount = Full;
        var previousSize = 1f;
        for (var height = tall * 0.8f; height > 0.01f; height *= 0.6f)
        {
            var count = GoreAmount.Count(Full, height);
            var size = GoreAmount.Size(1f, height);
            Assert.InRange(count, 1, previousCount);
            Assert.InRange(size, 0.01f, previousSize);
            previousCount = count;
            previousSize = size;
        }
        Assert.True(previousCount < Full / 4, "a speck of a body still bleeds like a big one");
        Assert.Equal(1, GoreAmount.Count(1, 0.001f));
    }
}
