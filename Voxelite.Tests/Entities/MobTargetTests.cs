using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>The mob managers' target rules.</summary>
public sealed class MobTargetTests
{
    public MobTargetTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    // Eye of a player standing on the y = 0 floor.
    private const float StandingEyeY = 1f + Camera.EyeHeight;

    private static ChunkManager StoneFloor() => MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);

    /// <summary>A target at a fixed eye that records every hit it takes.</summary>
    private sealed class RecordingTarget(Vector3 eye, bool immune = false, bool dead = false) : IMobTarget
    {
        public Vector3 Eye { get; } = eye;
        public bool IsImmune { get; } = immune || dead;
        public bool IsDead { get; } = dead;
        public List<int> Hits { get; } = [];

        public bool TakeHit(int damage, HitKind kind, Vector3 awayHorizontal, float knockbackSpeed, float lift,
            string? attacker = null)
        {
            Hits.Add(damage);
            return true;
        }

        public int DamageTaken
        {
            get
            {
                var sum = 0;
                foreach (var hit in Hits) sum += hit;
                return sum;
            }
        }
    }

    [Fact]
    public void NearestIgnoresADeadTargetEvenWhenItIsTheOnlyOne()
    {
        var mob = Vector3.Zero;
        var dead = new RecordingTarget(new Vector3(2f, 1f, 0f), dead: true);
        var alive = new RecordingTarget(new Vector3(-6f, 1f, 0f));

        Assert.Equal(1, MobTargets.Nearest([dead, alive], mob));
        Assert.Equal(-1, MobTargets.Nearest([dead], mob));
    }

    [Fact]
    public void ContactDamageLandsOnlyOnTheTouchedTarget()
    {
        var chunks = StoneFloor();
        var drops = new DropManager();
        var manager = new SlimeManager(EntityRegistry.Require("slime"));

        var bystander = new RecordingTarget(new Vector3(2.5f, StandingEyeY, 8.5f));
        var touched = new RecordingTarget(new Vector3(12.5f, StandingEyeY, 8.5f));

        // An airborne slime hanging in the touched player's body, well clear of the floor.
        var slime = manager.Spawn(new Vector3(touched.Eye.X, 2f, touched.Eye.Z));
        Assert.True(slime.CanDealContactDamage);
        Assert.True(MobTargets.BodyTouches(touched.Eye, slime.Position, Slime.HalfExtent));
        Assert.False(MobTargets.BodyTouches(bystander.Eye, slime.Position, Slime.HalfExtent));

        manager.Update(Dt, chunks, drops, [bystander, touched]);

        Assert.Empty(bystander.Hits);
        Assert.Single(touched.Hits);
        Assert.True(manager.DamageDealtThisFrame > 0);
        Assert.Equal(touched.DamageTaken, manager.DamageDealtThisFrame);
    }
}
