using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The King Crab (<see cref="KingCrab"/>), the beach's miniboss: it spawns only where the miniboss rules allow one,
/// notices a player who comes near (never one beyond its range or an immune one), threatens before it strikes, its
/// raised claws shield its front but not its flanks, and its telegraphed slam lands where it was aimed, so a player who
/// backs off or jumps clear takes nothing while one who stays is hit.
/// </summary>
public sealed class KingCrabTests
{
    public KingCrabTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static WildlifeManager NewManager(MobCaps? caps = null) =>
        new(WildlifeSpecies.Names.Select(EntityRegistry.Require), caps);

    private static KingCrab Standing(WildlifeManager manager, float x, float z) =>
        Assert.IsType<KingCrab>(manager.Spawn(KingCrab.EntityName,
            new Vector3(x, 1f + WildlifeSpecies.HeightOf(KingCrab.EntityName) * 0.5f, z), spawnIn: false));

    private static void Run(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float seconds)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
            manager.Update(Dt, chunks, drops, targets);
    }

    // A player standing on the floor distance blocks straight in front of the crab
    private static StubTarget InFront(KingCrab crab, float distance)
    {
        var at = crab.Position + crab.FacingDirection * distance;
        return new StubTarget(StubTarget.EyeAt(new Vector3(at.X, 1f, at.Z)));
    }

    [Fact]
    public void ItIsAMinibossTheMinibossRulesGate()
    {
        var type = EntityRegistry.Require(KingCrab.EntityName);
        Assert.True(type.IsMiniboss);

        var caps = new MobCaps { WorldTime = MobConfig.MinibossGraceSeconds };
        var manager = NewManager(caps);
        var here = new Vector3(0.5f, 2f, 0.5f);
        Assert.True(caps.AllowsMiniboss(here));
        Assert.NotNull(manager.Spawn(KingCrab.EntityName, here, spawnIn: false));
        Assert.False(caps.AllowsMiniboss(here + new Vector3(MobConfig.MinibossSpacingBlocks - 1f, 0f, 0f)));
    }

    [Fact]
    public void ItNoticesAPlayerWithinItsRangeButNotBeyondItNorAnImmuneOne()
    {
        var manager = NewManager();
        var crab = Standing(manager, 8f, 8f);
        var near = KingCrabConfig.NoticeRangeBlocks * 0.5f;
        var far = KingCrabConfig.NoticeRangeBlocks * 1.5f;

        Assert.True(crab.Heeds([InFront(crab, near)]));
        Assert.False(crab.Heeds([InFront(crab, far)]));
        var flier = InFront(crab, near);
        flier.IsFlying = true;
        Assert.False(crab.Heeds([flier]));
    }

    [Fact]
    public void ItsRaisedClawsShieldItsFrontButNotItsFlanks()
    {
        var manager = NewManager();
        var crab = Standing(manager, 8f, 8f);
        var front = crab.Position + crab.FacingDirection * 3f;
        var side = crab.Position + new Vector3(-crab.FacingDirection.Z, 0f, crab.FacingDirection.X) * 3f;
        var behind = crab.Position - crab.FacingDirection * 3f;
        const int blow = 40;

        // Claws down: a blow lands whole from anywhere
        Assert.Equal(crab.ScaleDamage(blow, side), crab.ScaleDamage(blow, front));

        crab.MirrorPosture(KingCrab.GuardBit);
        Assert.True(crab.IsGuarding);
        var guarded = crab.ScaleDamage(blow, front);
        Assert.InRange(guarded, 1, blow / 2);
        Assert.True(crab.ScaleDamage(blow, side) > guarded, "a flank blow should pay");
        Assert.True(crab.ScaleDamage(blow, behind) > guarded);
    }

    [Fact]
    public void AProvokedKingCrabThreatensBeforeItStrikes()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("sand").Id);
        var manager = NewManager();
        var crab = Standing(manager, 8f, 8f);
        var player = InFront(crab, 2f);

        Run(manager, chunks, [player], Dt * 3);
        Assert.True(crab.Animation.IsPlaying(Crab.ThreatenClip), "it should raise its claws in threat first");
        Assert.Equal(0, player.DamageTaken);
        Run(manager, chunks, [player], 8f);
        Assert.True(player.DamageTaken > 0, "a player who stays beside it should be struck");
    }

    // Provokes the crab at a player in front of it and runs until a slam starts; returns the player
    private static StubTarget UntilSlamStarts(WildlifeManager manager, ChunkManager chunks, KingCrab crab)
    {
        var player = InFront(crab, KingCrabConfig.SlamTriggerReach - 0.6f);
        crab.TakeDamage(1);
        for (var t = 0f; t < 10f && !crab.Animation.IsPlaying(KingCrab.SlamClip); t += Dt)
        {
            player.Eye = player.Eye with { X = crab.Position.X + crab.FacingDirection.X * (KingCrabConfig.SlamTriggerReach - 0.6f),
                Z = crab.Position.Z + crab.FacingDirection.Z * (KingCrabConfig.SlamTriggerReach - 0.6f) };
            Run(manager, chunks, [player], Dt);
        }
        Assert.True(crab.Animation.IsPlaying(KingCrab.SlamClip), "a provoked king crab with a player close should slam");
        return player;
    }

    private static void UntilSlamEnds(WildlifeManager manager, ChunkManager chunks, KingCrab crab, IMobTarget player)
    {
        for (var t = 0f; t < 5f && crab.Animation.IsPlaying(KingCrab.SlamClip); t += Dt)
            Run(manager, chunks, [player], Dt);
    }

    [Fact]
    public void ItsSlamHitsAPlayerWhoStaysWhereItWasAimed()
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("sand").Id);
        var manager = NewManager();
        var crab = Standing(manager, 8f, 8f);
        var player = UntilSlamStarts(manager, chunks, crab);
        var before = player.DamageTaken;
        player.Eye = StubTarget.EyeAt(crab.SlamPoint with { Y = 1f });
        UntilSlamEnds(manager, chunks, crab, player);
        Assert.True(player.DamageTaken > before, "the slam should land on a player standing where it was aimed");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlayerWhoBacksOffOrJumpsClearOfTheSlamTakesNothing(bool jump)
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("sand").Id);
        var manager = NewManager();
        var crab = Standing(manager, 8f, 8f);
        var player = UntilSlamStarts(manager, chunks, crab);
        var before = player.DamageTaken;

        if (jump)
        {
            player.Eye = StubTarget.EyeAt(crab.SlamPoint with { Y = 1f + KingCrabConfig.SlamHeightBlocks + 1.5f });
            player.IsGrounded = false;
        }
        else
        {
            var back = crab.FacingDirection * (KingCrabConfig.SlamForwardBlocks + KingCrabConfig.SlamRadiusBlocks + 2f);
            player.Eye = StubTarget.EyeAt(new Vector3(crab.Position.X + back.X, 1f, crab.Position.Z + back.Z));
        }
        UntilSlamEnds(manager, chunks, crab, player);
        Assert.Equal(before, player.DamageTaken);
    }
}
