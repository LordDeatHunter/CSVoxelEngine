using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The scorchback, driven headless: calm it leaves a player beside it alone; hurt it curls into a ball that
/// takes less from a blow; only its lunge hurts, each body in its way once (players and other mobs, never an
/// immune target or its own kind), while a ball that sits or rolls is harmless; low on health it rolls away
/// instead of lunging; its anger over, it stands up again; a ball neither breaks in a fall nor burns in lava;
/// a mirror takes its stance from the server; and it lives on Charred land only.
/// </summary>
public sealed class ScorchbackTests
{
    public ScorchbackTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static ChunkManager WideFloor() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);

    private static StubTarget PlayerAt(float x, float z) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    private static WildlifeManager NewManager(IReadOnlyList<Mob>? bystanders = null) =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require), bystanders: bystanders);

    private static Vector3 StandingAt(string name, float x, float z) =>
        new(x, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, z);

    private static Scorchback Standing(WildlifeManager manager, float x, float z) =>
        Assert.IsType<Scorchback>(manager.Spawn(Scorchback.EntityName, StandingAt(Scorchback.EntityName, x, z), spawnIn: false));

    // Steps the manager until the condition holds or the time runs out; true when it held
    private static bool RunUntil(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float seconds, Func<bool> done, Action? eachStep = null)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets);
            eachStep?.Invoke();
            if (done()) return true;
        }
        return false;
    }

    private static void Run(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float seconds, Action? eachStep = null) =>
        RunUntil(manager, chunks, targets, seconds, () => false, eachStep);

    private static float HorizontalDistance(Vector3 a, Vector3 b) => new Vector2(a.X - b.X, a.Z - b.Z).Length();

    [Fact]
    public void ACalmScorchbackLeavesThePlayerBesideItAlone()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var scorchback = Standing(manager, 8f, 8f);
        var player = PlayerAt(9.5f, 8f);

        Run(manager, chunks, [player], 4f, () => Assert.False(scorchback.IsBall));

        Assert.False(scorchback.IsProvoked);
        Assert.Equal(0, player.DamageTaken);
    }

    [Fact]
    public void AHurtScorchbackCurlsUpAndABallTakesLessFromTheSameBlow()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var scorchback = Standing(manager, 8f, 8f);
        const int blow = 20;

        Assert.Equal(blow, scorchback.ScaleDamage(blow, Vector3.Zero));
        scorchback.TakeDamage(1);
        Assert.True(scorchback.IsProvoked);

        // Nobody in sight: it curls up all the same and sits where it is
        var start = scorchback.Position;
        Run(manager, chunks, [], 1f);
        Assert.True(scorchback.IsBall, "a hurt scorchback curls up");
        Assert.True(HorizontalDistance(start, scorchback.Position) < 0.5f, "with nobody to go after it stays put");

        var curled = scorchback.ScaleDamage(blow, Vector3.Zero);
        Assert.InRange(curled, 1, blow - 1);
        Assert.True(scorchback.ScaleDamage(1, Vector3.Zero) >= 1, "a blow that lands always costs something");
    }

    [Fact]
    public void OnlyTheLungeHurtsAndItHitsEachBodyInItsWayOnce()
    {
        var chunks = WideFloor();
        var types = WildlifeSpecies.Names.Select(EntityRegistry.Require).ToArray();
        var bystanders = new List<Mob>();
        var manager = new WildlifeManager(types, bystanders: bystanders);
        var scorchback = Standing(manager, 2f, 8f);

        // In the lunge's path beside the player: a deer nobody updates, so it stands still, and another scorchback
        var player = PlayerAt(8f, 8f);
        var hovering = new StubTarget(player.Eye) { IsFlying = true };
        var deer = new Deer(EntityRegistry.Require(Deer.EntityName), StandingAt(Deer.EntityName, 7f, 8f), spawnIn: false);
        var fellow = new Scorchback(EntityRegistry.Require(Scorchback.EntityName),
            StandingAt(Scorchback.EntityName, 8f, 9f), spawnIn: false);
        bystanders.AddRange([scorchback, deer, fellow]);

        scorchback.TakeDamage(1);
        var launched = false;
        var hurtBeforeTheLunge = 0;
        IMobTarget[] targets = [player, hovering];
        var landed = RunUntil(manager, chunks, targets, 8f,
            () => launched && scorchback.State != Scorchback.Stance.Launched,
            () =>
            {
                if (scorchback.State == Scorchback.Stance.Launched) launched = true;
                if (!launched) hurtBeforeTheLunge = player.DamageTaken + (deer.MaxHealth - deer.Health);
            });

        Assert.True(launched, "a provoked scorchback in range lunges at its attacker");
        Assert.True(landed, "the lunge comes to an end");
        Assert.Equal(0, hurtBeforeTheLunge);
        Assert.Equal(scorchback.StrikeDamage, player.DamageTaken);
        Assert.Equal(0, hovering.DamageTaken);
        Assert.True(deer.Health < deer.MaxHealth, "a mob in the lunge's way is hurt too");
        Assert.True(deer.MaxHealth - deer.Health <= scorchback.StrikeDamage, "and only once");
        Assert.Equal(fellow.MaxHealth, fellow.Health);
        Assert.True(scorchback.IsBall, "after its lunge it is still curled");
    }

    [Fact]
    public void LowOnHealthItRollsAwayHarmlesslyInsteadOfLunging()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var scorchback = Standing(manager, 8f, 8f);
        var player = PlayerAt(8.6f, 8f);

        scorchback.TakeDamage(scorchback.MaxHealth - 1);
        Assert.True(scorchback.IsFleeing);

        var start = HorizontalDistance(scorchback.Position, player.Eye);
        Run(manager, chunks, [player], 3f, () => Assert.NotEqual(Scorchback.Stance.Launched, scorchback.State));

        Assert.True(scorchback.IsBall);
        Assert.True(HorizontalDistance(scorchback.Position, player.Eye) > start + 3f, "it should have rolled away");
        Assert.Equal(0, player.DamageTaken);
    }

    [Fact]
    public void ItStandsUpAgainOnceItsAngerHasRunOut()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var scorchback = Standing(manager, 8f, 8f);

        scorchback.TakeDamage(1);
        Run(manager, chunks, [], 1f);
        Assert.True(scorchback.IsBall);

        var stoodUp = RunUntil(manager, chunks, [], WildlifeConfig.ScorchbackAngerSeconds + 2f, () => !scorchback.IsBall);
        Assert.True(stoodUp, "left alone its anger ends and it uncurls");
        Assert.False(scorchback.IsProvoked);
        Assert.Equal(0, scorchback.Posture);
    }

    [Fact]
    public void ABallTakesNoFallDamageWhereOneOnItsFeetDoes()
    {
        var chunks = WideFloor();
        var manager = NewManager();
        var drop = new Vector3(0f, MobConfig.MobSafeFallBlocks + 8f, 0f);
        var walker = Assert.IsType<Scorchback>(manager.Spawn(Scorchback.EntityName,
            StandingAt(Scorchback.EntityName, 4f, 4f) + drop, spawnIn: false));
        var ball = Assert.IsType<Scorchback>(manager.Spawn(Scorchback.EntityName,
            StandingAt(Scorchback.EntityName, 12f, 12f) + drop, spawnIn: false));

        ball.TakeDamage(1);
        var afterTheBlow = ball.Health;
        Run(manager, chunks, [], 4f);

        Assert.True(walker.Health < walker.MaxHealth, "the fall should hurt one on its feet");
        Assert.Equal(afterTheBlow, ball.Health);
    }

    [Fact]
    public void LavaDoesNotBurnItsMoltenBody()
    {
        var chunks = WideFloor();
        var chunk = chunks.Chunks[Vector3.Zero];
        var lava = ContentRegistry.RequireBlock("lava").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        for (var y = 1; y <= 2; y++)
            chunk.SetBlockRaw(x, y, z, lava, 0);

        var manager = NewManager();
        var scorchback = Standing(manager, 5f, 5f);
        var boar = Assert.IsAssignableFrom<Animal>(manager.Spawn(Boar.EntityName, StandingAt(Boar.EntityName, 11f, 11f), spawnIn: false));

        Run(manager, chunks, [], 3f);

        Assert.Equal(scorchback.MaxHealth, scorchback.Health);
        Assert.False(scorchback.IsBall, "lava is no blow: it does not even provoke it");
        Assert.True(boar.Health < boar.MaxHealth, "the same lava burns any other animal");
    }

    [Fact]
    public void AMirrorTakesItsStanceFromTheServer()
    {
        var type = EntityRegistry.Require(Scorchback.EntityName);
        var mirror = new Scorchback(type, StandingAt(Scorchback.EntityName, 8f, 8f), spawnIn: false);

        foreach (var stance in Enum.GetValues<Scorchback.Stance>())
        {
            mirror.MirrorPosture((byte)stance);
            Assert.Equal(stance, mirror.State);
            Assert.Equal((byte)stance, mirror.Posture);
        }

        // A mirror is never the one that deals the blow's damage, but it knows it is a ball
        mirror.MirrorPosture((byte)Scorchback.Stance.Curled);
        Assert.True(mirror.IsBall);
        mirror.MirrorPosture(0);
        Assert.False(mirror.IsBall);
    }

    [Fact]
    public void ItLivesOnCharredLandOnlyAndIsNoSwimmer()
    {
        foreach (var biome in Enum.GetValues<Biome>())
        foreach (var nearWater in new[] { false, true })
        {
            var spawnsHere = Enumerable.Range(0, 200).Any(i =>
                WildlifeSpawnRules.Pick(biome, nearWater, i / 200f, _ => true)?.Kind == WildlifeKind.Scorchback);
            Assert.Equal(biome == Biome.Charred, spawnsHere);
        }

        Assert.False(WildlifeSpecies.Swims(WildlifeKind.Scorchback));
        Assert.False(WildlifeSpecies.Flies(WildlifeKind.Scorchback));
        Assert.All(WildlifeSpawnRules.Sea, rule => Assert.True(WildlifeSpecies.Swims(rule.Kind)));
    }
}
