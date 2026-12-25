using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player.Climate;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The yeti (<see cref="Yeti"/>), the frost lands' brute: it lives on the frozen wasteland and, rarer, in the taiga and
/// nowhere else; it notices a player who comes near, roars before it strikes, and its roar builds the cold gauge of
/// everybody in reach without hurting them (warm clothes soften that cold, never cancel it); its telegraphed slam lands
/// in a ring a step back or a jump clears; its boulder comes down on a player who keeps their distance; and a mirror
/// that is only told the attack count shows the same slam.
/// </summary>
public sealed class YetiTests
{
    public YetiTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static ChunkManager Snowfield() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("igloo_bricks").Id);

    private static Yeti Standing(WildlifeManager manager, float x, float z) =>
        Assert.IsType<Yeti>(manager.Spawn(Yeti.EntityName,
            new Vector3(x, 1f + WildlifeSpecies.HeightOf(Yeti.EntityName) * 0.5f, z), spawnIn: false));

    private static void Run(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets, float seconds)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
            manager.Update(Dt, chunks, drops, targets);
    }

    // A player standing on the floor distance blocks straight in front of the yeti
    private static StubTarget InFront(Yeti yeti, float distance)
    {
        var at = yeti.Position + yeti.FacingDirection * distance;
        return new StubTarget(StubTarget.EyeAt(new Vector3(at.X, 1f, at.Z)));
    }

    private static float Weight(Biome biome) => WildlifeSpawnRules.All
        .Where(r => r.Kind == WildlifeKind.Yeti && r.LivesIn(biome, nearWater: false))
        .Sum(r => r.Weight);

    [Fact]
    public void ItLivesOnTheFrozenWastelandMoreThanInTheTaigaAndNowhereElse()
    {
        Assert.True(Weight(Biome.Frozen) > Weight(Biome.Taiga) * 2f, "the wasteland should hold far more yetis");
        Assert.True(Weight(Biome.Taiga) > 0f, "a few should roam the taiga");
        foreach (var biome in Enum.GetValues<Biome>())
            if (biome is not (Biome.Frozen or Biome.Taiga)) Assert.Equal(0f, Weight(biome));
    }

    [Fact]
    public void ItHuntsByDayAndByNight()
    {
        foreach (var rule in WildlifeSpawnRules.All.Where(r => r.Kind == WildlifeKind.Yeti))
        {
            var home = rule.Biomes[0];
            Assert.True(rule.LivesIn(home, nearWater: false, night: 0f));
            Assert.True(rule.LivesIn(home, nearWater: false, night: 1f));
        }
    }

    [Fact]
    public void ItNoticesAPlayerWithinItsRangeButNotBeyondItNorAnImmuneOne()
    {
        var manager = NewManager();
        var yeti = Standing(manager, 8f, 8f);
        var near = YetiConfig.NoticeRangeBlocks * 0.5f;

        Assert.True(yeti.Heeds([InFront(yeti, near)]));
        Assert.False(yeti.Heeds([InFront(yeti, YetiConfig.NoticeRangeBlocks * 1.5f)]));
        var flier = InFront(yeti, near);
        flier.IsFlying = true;
        Assert.False(yeti.Heeds([flier]));
    }

    [Fact]
    public void AnAngryYetiStandsDownOnceThePlayerItHuntedCanNoLongerBeHurt()
    {
        var chunks = Snowfield();
        var manager = NewManager();
        var yeti = Standing(manager, 8f, 8f);
        var player = InFront(yeti, 3f);
        Run(manager, chunks, [player], 3f);
        Assert.True(yeti.IsProvoked);
        Assert.True(yeti.AttackCount > 0);

        // The player turns creative and stays put: no further attack starts, and the anger runs out
        player.IsFlying = true;
        Run(manager, chunks, [player], 2f);
        var attacks = yeti.AttackCount;
        Run(manager, chunks, [player], YetiConfig.AngerSeconds + 2f);
        Assert.Equal(attacks, yeti.AttackCount);
        Assert.False(yeti.IsProvoked);
    }

    [Fact]
    public void ItRoarsBeforeItStrikesAndTheRoarChillsEverybodyNearWithoutHurtingThem()
    {
        var chunks = Snowfield();
        var manager = NewManager();
        var yeti = Standing(manager, 8f, 8f);
        var near = InFront(yeti, YetiConfig.RoarRadiusBlocks * 0.5f);
        var far = InFront(yeti, YetiConfig.RoarRadiusBlocks + 6f);

        Run(manager, chunks, [near, far], Dt * 3);
        Assert.True(yeti.Animation.IsPlaying(Yeti.RoarClip), "its first sight of a player should be a roar");
        for (var t = 0f; t < 4f && yeti.Animation.IsPlaying(Yeti.RoarClip); t += Dt)
            Run(manager, chunks, [near, far], Dt);

        Assert.True(near.Chilled > 0f, "the roar should build the cold of a player in reach");
        Assert.Equal(0f, far.Chilled);
        Assert.Equal(0, near.DamageTaken);
        Assert.True(yeti.TryTakeRoarShown(), "the roar should be shown once");
        Assert.False(yeti.TryTakeRoarShown());
    }

    [Fact]
    public void WarmClothesSoftenAMobsChillButNeverCancelIt()
    {
        var bare = new ClimateExposure();
        var warm = new ClimateExposure();
        var warmest = new ClimateExposure();
        bare.Chill(YetiConfig.RoarChill, ClimateProtection.None);
        warm.Chill(YetiConfig.RoarChill, new ClimateProtection(0.3f, 0f, 0f));
        warmest.Chill(YetiConfig.RoarChill, new ClimateProtection(1f, 0f, 0f));

        Assert.True(bare.Cold > warm.Cold, "worn warmth should hold off a share of the chill");
        Assert.True(warm.Cold >= warmest.Cold);
        Assert.True(warmest.Cold > 0f, "no coat cancels a frost mob's chill");
        Assert.True(bare.Cold < ClimateConfig.HurtThreshold, "one roar alone should not start the cold's damage");
    }

    // Runs past the opening roar with a player close in front of it until a slam starts; returns the player
    private static StubTarget UntilSlamStarts(WildlifeManager manager, ChunkManager chunks, Yeti yeti)
    {
        const float reach = YetiConfig.SlamTriggerReach - 0.8f;
        var player = InFront(yeti, reach);
        for (var t = 0f; t < 12f && !yeti.Animation.IsPlaying(Yeti.SlamClip); t += Dt)
        {
            var at = yeti.Position + yeti.FacingDirection * reach;
            player.Eye = StubTarget.EyeAt(new Vector3(at.X, 1f, at.Z));
            Run(manager, chunks, [player], Dt);
        }
        Assert.True(yeti.Animation.IsPlaying(Yeti.SlamClip), "a yeti with a player close should slam");
        return player;
    }

    private static void UntilSlamEnds(WildlifeManager manager, ChunkManager chunks, Yeti yeti, IMobTarget player)
    {
        for (var t = 0f; t < 5f && yeti.Animation.IsPlaying(Yeti.SlamClip); t += Dt)
            Run(manager, chunks, [player], Dt);
    }

    [Fact]
    public void ItsSlamIsTelegraphedAndHitsAPlayerWhoStaysInTheRing()
    {
        var chunks = Snowfield();
        var manager = NewManager();
        var yeti = Standing(manager, 8f, 8f);
        var player = UntilSlamStarts(manager, chunks, yeti);
        var before = player.DamageTaken;
        player.Eye = StubTarget.EyeAt(yeti.SlamPoint with { Y = 1f });
        // The raised fists alone warn of it: long enough to react and step back
        Run(manager, chunks, [player], 0.5f);
        Assert.Equal(before, player.DamageTaken);
        UntilSlamEnds(manager, chunks, yeti, player);

        Assert.True(player.DamageTaken > before, "the slam should land on a player standing in its ring");
        Assert.True(yeti.TryTakeSlamLanded(out var at), "the looks should be told where the fists landed");
        Assert.Equal(yeti.SlamPoint, at);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APlayerWhoBacksOffOrJumpsClearOfTheSlamTakesNothing(bool jump)
    {
        var chunks = Snowfield();
        var manager = NewManager();
        var yeti = Standing(manager, 8f, 8f);
        var player = UntilSlamStarts(manager, chunks, yeti);
        var before = player.DamageTaken;

        if (jump)
        {
            player.Eye = StubTarget.EyeAt(yeti.SlamPoint with { Y = 1f + YetiConfig.SlamHeightBlocks + 1.5f });
            player.IsGrounded = false;
        }
        else
        {
            var back = yeti.FacingDirection * (YetiConfig.SlamForwardBlocks + YetiConfig.SlamRadiusBlocks + 2f);
            player.Eye = StubTarget.EyeAt(new Vector3(yeti.Position.X + back.X, 1f, yeti.Position.Z + back.Z));
        }
        UntilSlamEnds(manager, chunks, yeti, player);
        Assert.Equal(before, player.DamageTaken);
    }

    [Fact]
    public void ItLobsABoulderOntoAPlayerWhoKeepsTheirDistance()
    {
        var chunks = Snowfield();
        var manager = NewManager();
        var yeti = Standing(manager, 8f, 8f);
        var distance = (YetiConfig.ThrowMinBlocks + YetiConfig.ThrowMaxBlocks) * 0.5f;
        var player = InFront(yeti, distance);
        var feet = player.Eye;

        var flew = false;
        for (var t = 0f; t < 20f && player.DamageTaken == 0; t += Dt)
        {
            // The player holds their ground however the yeti closes in, and keeps out of its reach
            if (Vector3.Distance(yeti.Position, feet) < YetiConfig.ThrowMinBlocks) break;
            Run(manager, chunks, [player], Dt);
            flew |= manager.Boulders.Count > 0;
        }

        Assert.True(flew, "a yeti with a player at range should throw a boulder");
        Assert.True(player.DamageTaken > 0, "the boulder should come down on a player who stands still");
    }

    [Theory]
    [InlineData(0.1f)]
    [InlineData(0.5f)]
    [InlineData(0.9f)]
    public void ABoulderComesDownOnItsMarkAnywhereInTheThrowBand(float share)
    {
        var distance = YetiConfig.ThrowMinBlocks + (YetiConfig.ThrowMaxBlocks - YetiConfig.ThrowMinBlocks) * share;
        var from = new Vector3(0f, 4f, 0f);
        var mark = new Vector3(distance, 1.5f, 0f);
        var velocity = Yeti.LobVelocity(from, mark);
        Assert.True(velocity.Y > 0f, "the boulder is lobbed upward");

        var at = from;
        var best = float.MaxValue;
        for (var t = 0f; t < 10f && at.Y > 0f; t += 1f / 240f)
        {
            velocity.Y -= ThrownProjectile.Gravity / 240f;
            at += velocity / 240f;
            best = MathF.Min(best, Vector3.Distance(at, mark));
        }
        Assert.True(best < 0.5f, $"it passed {best:0.00} blocks from its mark {distance:0.0} blocks away");
    }

    [Fact]
    public void AMirrorToldOnlyTheAttackCountShowsTheSameSlam()
    {
        var type = EntityRegistry.Require(Yeti.EntityName);
        var mirror = new Yeti(type, new Vector3(8f, 2.5f, 8f), spawnIn: false);
        mirror.MirrorAttackCount(0);
        Assert.False(mirror.Animation.IsPlaying(Yeti.SlamClip));

        // The next count whose variant is the slam, as the server's StartAttack would have advanced it
        var count = 1;
        while (mirror.AttackClipFor(count) != Yeti.SlamClip) count++;
        mirror.MirrorAttackCount(count);
        Assert.True(mirror.Animation.IsPlaying(Yeti.SlamClip));
        Assert.Null(mirror.SlamRing01);

        var landed = false;
        for (var t = 0f; t < 4f && !landed; t += Dt)
        {
            mirror.AnimateMirror(Dt);
            landed = mirror.TryTakeSlamLanded(out _);
        }
        Assert.True(landed, "the mirror's own clip should land the slam for its looks");
        Assert.NotNull(mirror.SlamRing01);
    }
}
