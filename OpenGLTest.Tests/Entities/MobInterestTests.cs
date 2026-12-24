using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Entities.Slimes;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>
/// Taking and losing interest (<see cref="MobInterest"/>, <see cref="Mob.PickTarget"/>): a mob takes up only a target
/// it sees, gives it up once it has not seen it for the whole sightless stretch and takes it back once seen, a new
/// target starts the count over, a mob chasing nobody wanders, and one idle long and far from everyone fades out.
/// </summary>
public sealed class MobInterestTests
{
    public MobInterestTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private sealed class Target(Vector3 eye) : IMobTarget
    {
        public Vector3 Eye { get; } = eye;
        public bool IsImmune => false;
        public bool TakeHit(int damage, HitKind kind, Vector3 awayHorizontal, float knockbackSpeed, float lift, string? attacker = null) => true;
    }

    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;

    // Raises (or takes down) a wall across x = 8 from y = 1 to the chunk top, over the given z cells.
    private static void Wall(ChunkManager chunks, ushort block, int minZ = 0, int maxZ = Chunk.Size - 1)
    {
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var y = 1; y < Chunk.Size; y++)
        for (var z = minZ; z <= maxZ; z++)
            chunk.SetBlockRaw(8, y, z, block, 0);
    }

    // Asks the mob for its target over a stretch of time: the last answer.
    private static int Chased(Mob mob, IMobTarget[] targets, ChunkManager chunks, float seconds)
    {
        var chased = -1;
        for (var t = 0f; t < seconds; t += Dt) chased = mob.PickTarget(targets, Dt, chunks);
        return chased;
    }

    private static Slime SlimeAt(float x, float z) =>
        new(EntityRegistry.Require("slime"), new Vector3(x, 1.05f + Slime.HalfExtent, z));

    [Fact]
    public void ATargetBehindAWallIsNeverTakenUpUntilItIsSeen()
    {
        var chunks = MobTestWorld.Floor(Stone);
        Wall(chunks, Stone);
        var slime = SlimeAt(4.5f, 8.5f);
        IMobTarget[] targets = [new Target(new Vector3(12.5f, 1f + Camera.EyeHeight, 8.5f))];

        for (var t = 0f; t < 3f; t += Dt)
            Assert.Equal(-1, slime.PickTarget(targets, Dt, chunks));
        Assert.True(slime.Interest.IdleSeconds > 2.5f, "a mob that sees nobody was not idle");

        Wall(chunks, 0);
        Assert.Equal(0, Chased(slime, targets, chunks, MobConfig.MobSightCheckSeconds + 0.1f));
    }

    [Fact]
    public void ATargetThatHidesIsChasedForTheSightlessStretchThenForgottenUntilSeen()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var slime = SlimeAt(4.5f, 8.5f);
        IMobTarget[] targets = [new Target(new Vector3(12.5f, 1f + Camera.EyeHeight, 8.5f))];
        Assert.Equal(0, slime.PickTarget(targets, Dt, chunks));

        Wall(chunks, Stone);
        for (var t = 0f; t < MobConfig.MobLoseInterestSeconds - 0.25f; t += Dt)
            Assert.Equal(0, slime.PickTarget(targets, Dt, chunks));
        // Up to one sight check passes before it learns the line is blocked
        Assert.Equal(-1, Chased(slime, targets, chunks, MobConfig.MobSightCheckSeconds + 0.5f));

        Wall(chunks, 0);
        Assert.Equal(0, Chased(slime, targets, chunks, MobConfig.MobSightCheckSeconds + 0.1f));
    }

    [Fact]
    public void AMobChasesTheTargetItSeesOverANearerOneBehindAWall()
    {
        var chunks = MobTestWorld.Floor(Stone);
        Wall(chunks, Stone, minZ: 6, maxZ: 10);
        var slime = SlimeAt(4.5f, 8.5f);
        var hidden = new Target(new Vector3(10.5f, 1f + Camera.EyeHeight, 8.5f));
        var seen = new Target(new Vector3(4.5f, 1f + Camera.EyeHeight, 18.5f));

        Assert.Equal(1, slime.PickTarget([hidden, seen], Dt, chunks));
        // The index follows the target, not its place in the list
        Assert.Equal(0, slime.PickTarget([seen, hidden], Dt, chunks));
    }

    [Fact]
    public void AClearLineKeepsTheChaseGoing()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var slime = SlimeAt(4.5f, 8.5f);
        IMobTarget[] targets = [new Target(new Vector3(12.5f, 1f + Camera.EyeHeight, 8.5f))];
        for (var t = 0f; t < MobConfig.MobLoseInterestSeconds * 2f; t += Dt)
            Assert.Equal(0, slime.PickTarget(targets, Dt, chunks));
        Assert.Equal(0f, slime.Interest.IdleSeconds);
    }

    [Fact]
    public void ANewTargetStartsTheCountOver()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var slime = SlimeAt(4.5f, 8.5f);
        IMobTarget[] first = [new Target(new Vector3(12.5f, 1f + Camera.EyeHeight, 8.5f))];
        IMobTarget[] second = [new Target(new Vector3(12.5f, 1f + Camera.EyeHeight, 6.5f))];
        var most = MobConfig.MobLoseInterestSeconds * 0.75f;
        var check = MobConfig.MobSightCheckSeconds + 0.1f;

        // Most of the stretch is spent on the first, out of sight
        Assert.Equal(0, slime.PickTarget(first, Dt, chunks));
        Wall(chunks, Stone);
        Assert.Equal(0, Chased(slime, first, chunks, most));
        // The second, seen once, gets a whole stretch of its own
        Wall(chunks, 0);
        Assert.Equal(0, Chased(slime, second, chunks, check));
        Wall(chunks, Stone);
        Assert.Equal(0, Chased(slime, second, chunks, most));
    }

    [Fact]
    public void OnlyALongIdleFarFromEveryTargetDespawns()
    {
        var far = MobConfig.MobIdleDespawnMinDistanceBlocks + 1f;
        var near = MobConfig.MobIdleDespawnMinDistanceBlocks - 1f;
        var long_ = MobConfig.MobIdleDespawnSeconds + 0.1f;
        var short_ = MobConfig.MobIdleDespawnSeconds - 0.1f;
        Assert.True(MobInterest.ShouldIdleDespawn(long_, far * far));
        Assert.False(MobInterest.ShouldIdleDespawn(short_, far * far));
        Assert.False(MobInterest.ShouldIdleDespawn(long_, near * near));
    }

    [Fact]
    public void ATargetFarOverheadCountsAsFar()
    {
        var target = new Target(new Vector3(3f, 40f, 0f));
        var under = new Vector3(3f, 0f, 0f);
        Assert.Equal(0f, MobTargets.MinHorizontalDistanceSquared([target], under));
        Assert.True(MobInterest.ShouldIdleDespawn(MobConfig.MobIdleDespawnSeconds + 1f,
            MobTargets.MinDistanceSquared([target], under)));
    }

    [Fact]
    public void AWanderGoalLiesWithinTheWanderRing()
    {
        var origin = new Vector3(5f, 3f, -7f);
        for (var a = 0f; a < 1f; a += 0.1f)
        for (var r = 0f; r < 1f; r += 0.1f)
        {
            var goal = MobInterest.WanderPoint(origin, a, r);
            var d = MathF.Sqrt((goal.X - origin.X) * (goal.X - origin.X) + (goal.Z - origin.Z) * (goal.Z - origin.Z));
            Assert.InRange(d, MobConfig.MobWanderMinRadiusBlocks - 1e-3f,
                MobConfig.MobWanderMaxRadiusBlocks + 1e-3f);
        }
    }

    // A slime sealed in a one-cell stone box at (x, 1, z) on the floor: it can neither move nor see out.
    private static void Box(ChunkManager chunks, int x, int z)
    {
        var chunk = chunks.Chunks[Vector3.Zero];
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = 0; dy <= 2; dy++)
        for (var dz = -1; dz <= 1; dz++)
            if (dx != 0 || dy != 1 || dz != 0)
                chunk.SetBlockRaw(x + dx, dy, z + dz, Stone, 0);
    }

    [Fact]
    public void AnIdleSlimeFarFromItsTargetFadesOutAndANearerOneStays()
    {
        var chunks = MobTestWorld.Floor(Stone);
        Box(chunks, 2, 2);
        Box(chunks, 8, 2);
        var manager = new SlimeManager(EntityRegistry.Require("slime"));
        var drops = new DropManager();
        var target = new Target(new Vector3(28.5f, 1f + Camera.EyeHeight, 2.5f));
        // 26 and 20 blocks off: both inside the notice range, one past the idle despawn distance
        var farSlime = manager.Spawn(new Vector3(2.5f, 1.02f + Slime.HalfExtent, 2.5f))!;
        var nearSlime = manager.Spawn(new Vector3(8.5f, 1.02f + Slime.HalfExtent, 2.5f))!;

        var total = MobConfig.MobLoseInterestSeconds + MobConfig.MobIdleDespawnSeconds + 1f;
        for (var t = 0f; t < total && !farSlime.IsDying; t += Dt)
            manager.Update(Dt, chunks, drops, [target]);

        Assert.True(farSlime.IsDying, "the idle slime far from its target never despawned");
        Assert.False(nearSlime.IsDying, "the idle slime near its target despawned");
        Assert.Empty(drops.Drops);
    }

    [Fact]
    public void AMobChasingNobodyWandersButStandsStillWithNobodyInPlay()
    {
        var chunks = MobTestWorld.Floor(Stone);
        var unnoticed = new Target(new Vector3(8.5f + MobConfig.MobNoticeRadiusBlocks + 8f,
            1f + Camera.EyeHeight, 8.5f));

        var wanderer = new GoblinManager(EntityRegistry.Require("goblin"));
        var walker = wanderer.Spawn(new Vector3(8.5f, 1f + Goblin.Height * 0.5f, 8.5f), ammo: 0)!;
        var idle = new GoblinManager(EntityRegistry.Require("goblin"));
        var stander = idle.Spawn(new Vector3(8.5f, 1f + Goblin.Height * 0.5f, 8.5f), ammo: 0)!;
        var drops = new DropManager();
        var start = walker.Position;
        for (var t = 0f; t < 4f; t += Dt)
        {
            wanderer.Update(Dt, chunks, drops, [unnoticed]);
            idle.Update(Dt, chunks, drops, Array.Empty<IMobTarget>());
        }

        float Moved(Mob mob) => MathF.Sqrt((mob.Position.X - start.X) * (mob.Position.X - start.X)
                                           + (mob.Position.Z - start.Z) * (mob.Position.Z - start.Z));
        Assert.True(Moved(walker) > 0.5f, "a goblin chasing nobody never wandered");
        Assert.True(Moved(stander) < 0.05f, "a goblin with nobody in play wandered");

        var slimes = new SlimeManager(EntityRegistry.Require("slime"));
        var slime = slimes.Spawn(new Vector3(8.5f, 1.02f + Slime.HalfExtent, 8.5f))!;
        var slimeStart = slime.Position;
        for (var t = 0f; t < 4f; t += Dt)
            slimes.Update(Dt, chunks, drops, [unnoticed]);
        var slimeMoved = MathF.Sqrt((slime.Position.X - slimeStart.X) * (slime.Position.X - slimeStart.X)
                                    + (slime.Position.Z - slimeStart.Z) * (slime.Position.Z - slimeStart.Z));
        Assert.True(slimeMoved > 0.5f, "a slime chasing nobody never hopped off to wander");
    }
}
