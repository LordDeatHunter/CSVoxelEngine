using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// The giant scarab (<see cref="GiantScarab"/>): it notices a player near it, snaps up close, and from a few blocks
/// charges after a tell, in a straight line it cannot bend; the charge throws whoever it meets and leaves the scarab
/// winded when it meets nobody. Its shell turns most of a frontal blow, never one from behind, the side or below,
/// and none while it is winded. It lives in the desert's caves, comes onto the sand only at night and only a few at
/// a time, and under the open sky it digs in by morning.
/// </summary>
public sealed class GiantScarabTests
{
    public GiantScarabTests() => TestContent.EnsureLoaded();

    private const float Dt = 1f / 60f;

    private static WildlifeManager NewManager() => new(WildlifeSpecies.Names.Select(EntityRegistry.Require));

    private static ChunkManager Sand() => MobTestWorld.WideFloor(ContentRegistry.RequireBlock("sand").Id);

    private static GiantScarab Standing(WildlifeManager manager, float x, float z, float floor = 0f) =>
        Assert.IsType<GiantScarab>(manager.Spawn(GiantScarab.EntityName,
            new Vector3(x, floor + 1f + WildlifeSpecies.HeightOf(GiantScarab.EntityName) * 0.5f, z), spawnIn: false));

    // A player standing on the floor distance blocks straight in front of the scarab
    private static StubTarget InFront(GiantScarab scarab, float distance)
    {
        var at = scarab.Position + scarab.FacingDirection * distance;
        return new StubTarget(StubTarget.EyeAt(new Vector3(at.X, 1f, at.Z)));
    }

    private static bool RunUntil(WildlifeManager manager, ChunkManager chunks, IReadOnlyList<IMobTarget> targets,
        float seconds, Func<bool> done, float night = 1f)
    {
        var drops = new DropManager();
        for (var t = 0f; t < seconds; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets, night: night);
            if (done()) return true;
        }
        return false;
    }

    private static float MidCharge => (GiantScarabConfig.ChargeMinRangeBlocks + GiantScarabConfig.ChargeMaxRangeBlocks) * 0.5f;

    [Fact]
    public void ItNoticesAPlayerWithinItsRangeButNotBeyondItNorAnImmuneOne()
    {
        var manager = NewManager();
        var scarab = Standing(manager, 8f, 8f);

        Assert.True(scarab.Heeds([InFront(scarab, GiantScarabConfig.NoticeRangeBlocks * 0.5f)]));
        Assert.False(scarab.Heeds([InFront(scarab, GiantScarabConfig.NoticeRangeBlocks * 1.5f)]));
        var flier = InFront(scarab, GiantScarabConfig.NoticeRangeBlocks * 0.5f);
        flier.IsFlying = true;
        Assert.False(scarab.Heeds([flier]));
    }

    [Fact]
    public void ItsShellTurnsAFrontalBlowButNotOneFromBehindTheSideOrBelow()
    {
        var manager = NewManager();
        var scarab = Standing(manager, 8f, 8f);
        var forward = scarab.FacingDirection;
        var front = scarab.Position + forward * 2f;
        var side = scarab.Position + new Vector3(-forward.Z, 0f, forward.X) * 2f;
        var behind = scarab.Position - forward * 2f;
        var below = scarab.Feet + forward * 0.5f - new Vector3(0f, 1f, 0f);
        const int blow = 40;

        var whole = scarab.ScaleDamage(blow, behind);
        var turned = scarab.ScaleDamage(blow, front);
        Assert.True(turned >= 1 && turned < whole * 0.6f, $"a frontal blow should mostly glance off ({turned} of {whole})");
        Assert.Equal(whole, scarab.ScaleDamage(blow, side));
        Assert.Equal(whole, scarab.ScaleDamage(blow, below));
    }

    [Fact]
    public void UpCloseItSnapsWithoutCharging()
    {
        var chunks = Sand();
        var manager = NewManager();
        var scarab = Standing(manager, 8f, 8f);
        var player = InFront(scarab, GiantScarabConfig.SnapReach * 0.6f);

        var charged = false;
        Assert.True(RunUntil(manager, chunks, [player], 6f, () =>
        {
            charged |= scarab.IsCharging || scarab.Animation.IsPlaying(GiantScarab.WindupClip);
            return player.DamageTaken > 0;
        }), "a player beside it should be bitten");
        Assert.False(charged);
    }

    [Fact]
    public void ItsChargeComesAfterATellAndThrowsThePlayerWhoStays()
    {
        var chunks = Sand();
        var manager = NewManager();
        var scarab = Standing(manager, 8f, 8f);
        var player = InFront(scarab, MidCharge);

        Assert.True(RunUntil(manager, chunks, [player], 12f, () => scarab.Animation.IsPlaying(GiantScarab.WindupClip)),
            "it should wind up a charge at a player a few blocks off");
        Assert.False(scarab.IsCharging);
        var tellAt = scarab.Position;

        Assert.True(RunUntil(manager, chunks, [player], 3f, () => scarab.IsCharging), "the tell should end in the charge");
        Assert.Equal(0, player.DamageTaken);
        Assert.True(Vector3.Distance(tellAt, scarab.Position) < 0.5f, "it stands its ground through the tell");

        Assert.True(RunUntil(manager, chunks, [player], 3f, () => player.DamageTaken > 0), "the charge should reach a player who stays");
        Assert.True(player.KnockbackTaken > GiantScarabConfig.SnapKnockbackSpeed, "the horn should throw harder than the jaws");
        RunUntil(manager, chunks, [player], Dt * 3, () => false);
        Assert.False(scarab.IsWinded, "a charge that landed does not wind it");
    }

    [Fact]
    public void AChargeThatMeetsNobodyRunsStraightOnAndLeavesItWindedAndOpen()
    {
        var chunks = Sand();
        var manager = NewManager();
        var scarab = Standing(manager, 8f, 8f);
        var player = InFront(scarab, MidCharge);

        Assert.True(RunUntil(manager, chunks, [player], 12f, () => scarab.IsCharging));
        var heading = scarab.FacingDirection;
        var from = scarab.Position;
        // The player steps well out of its line
        var aside = new Vector3(-heading.Z, 0f, heading.X) * 6f;
        player.Eye += aside;

        var bent = false;
        Assert.True(RunUntil(manager, chunks, [player], 4f, () =>
        {
            if (scarab.IsCharging) bent |= Vector3.Dot(scarab.FacingDirection, heading) < 0.98f;
            return !scarab.IsCharging;
        }));
        Assert.False(bent, "it must not steer after the player mid-charge");
        var run = scarab.Position - from;
        Assert.True(Vector3.Dot(Vector3.Normalize(run), heading) > 0.98f && run.Length() > 2f, "it should have run on along its line");
        Assert.Equal(0, player.DamageTaken);

        RunUntil(manager, chunks, [player], Dt * 3, () => false);
        Assert.True(scarab.IsWinded, "a miss should leave it winded");

        // Winded, its shell covers nothing and it neither closes in nor strikes
        const int blow = 40;
        var front = scarab.Position + scarab.FacingDirection * 2f;
        var behind = scarab.Position - scarab.FacingDirection * 2f;
        Assert.True(scarab.ScaleDamage(blow, front) >= blow, "a winded scarab has no cover in front");
        Assert.Equal(scarab.ScaleDamage(blow, behind), scarab.ScaleDamage(blow, front));
        // (once it has skidded to a halt)
        RunUntil(manager, chunks, [player], 0.6f, () => false);
        var rest = scarab.Position;
        RunUntil(manager, chunks, [player], 0.5f, () => false);
        Assert.True(Vector3.Distance(rest, scarab.Position) < 0.6f);
        Assert.Equal(0, player.DamageTaken);

        // It gets its breath back
        Assert.True(RunUntil(manager, chunks, [player], 6f, () => !scarab.IsWinded));
    }

    [Fact]
    public void OnTheSandItIsACreatureOfTheNightAndOnlyAFewAtATime()
    {
        var rule = Assert.Single(WildlifeSpawnRules.All, r => r.Kind == WildlifeKind.GiantScarab);
        Assert.True(rule.LivesIn(Biome.Desert, nearWater: false, night: 1f));
        Assert.False(rule.LivesIn(Biome.Desert, nearWater: false, night: 0f));
        Assert.False(rule.LivesIn(Biome.Forest, nearWater: false, night: 1f));
        // In its caves the hour means nothing: the species itself keeps no hours
        Assert.Equal(CritterHours.Any, WildlifeSpecies.HoursOf(WildlifeKind.GiantScarab));

        var manager = NewManager();
        var spot = new Vector3(8f, 1f, 8f);
        Assert.True(GiantScarabSpawns.SurfaceHasRoom(manager.Mobs, spot));
        for (var i = 0; i < GiantScarabConfig.SurfaceMaxNearby; i++) Standing(manager, 4f + i * 3f, 8f);
        Assert.False(GiantScarabSpawns.SurfaceHasRoom(manager.Mobs, spot));
        Assert.True(GiantScarabSpawns.SurfaceHasRoom(manager.Mobs,
            spot + new Vector3(GiantScarabConfig.SurfaceCrowdRadiusBlocks * 2f, 0f, 0f)));
    }

    [Theory]
    [InlineData(CaveBiome.DesertEcho, true)]
    [InlineData(CaveBiome.Plain, false)]
    public void UndergroundItSpawnsOnlyInTheDesertsCaves(CaveBiome biome, bool spawns)
    {
        var chunks = CaveTestWorld.Cave(sun: 0);
        var target = new StubTarget(CaveTestWorld.EyeOnFloor());
        var found = false;
        for (var i = 0; i < 40 && !found; i++)
            found = GiantScarabSpawns.TryFindCaveFloor(chunks, target, out _, out _, out _, (_, _, _, _) => biome);
        Assert.Equal(spawns, found);
    }

    [Fact]
    public void UnderTheOpenSkyItDigsInByMorningAndIsGoneWithoutLoot()
    {
        var chunks = Sand();
        var manager = NewManager();
        var scarab = Standing(manager, 8f, 8f);
        var far = new StubTarget(StubTarget.EyeAt(new Vector3(8f + GiantScarabConfig.NoticeRangeBlocks * 3f, 1f, 8f)));
        var drops = new DropManager();

        // Through the night it stays
        RunUntil(manager, chunks, [far], 4f, () => false, night: 1f);
        Assert.False(scarab.IsBurrowing);

        // Morning: it digs in, sinks out of sight and is taken out of the world
        Assert.True(RunUntil(manager, chunks, [far], 4f, () => scarab.IsBurrowing, night: 0f), "it should start to dig in");
        for (var t = 0f; t < 10f && manager.Mobs.Contains(scarab); t += Dt)
            manager.Update(Dt, chunks, drops, [far], night: 0f);
        Assert.DoesNotContain(scarab, manager.Mobs);
        Assert.Empty(drops.Drops);
    }

    [Fact]
    public void InACaveTheMorningMeansNothingToIt()
    {
        var chunks = CaveTestWorld.Cave(sun: 0);
        var manager = NewManager();
        var scarab = Standing(manager, 0.5f, 0.5f, CaveTestWorld.Floor);
        var far = new StubTarget(CaveTestWorld.EyeOnFloor() + new Vector3(GiantScarabConfig.NoticeRangeBlocks * 3f, 0f, 0f));

        RunUntil(manager, chunks, [far], 5f, () => false, night: 0f);
        Assert.False(scarab.IsBurrowing);
        Assert.Contains(scarab, manager.Mobs);
    }

    [Fact]
    public void ABlowKeepsItOnTheSurfacePastDawnToFinishTheFight()
    {
        Assert.True(GiantScarab.MustLeave(night: 0f, skyLight: 15));
        Assert.False(GiantScarab.MustLeave(night: 1f, skyLight: 15));
        Assert.False(GiantScarab.MustLeave(night: 0f, skyLight: 0));

        var chunks = Sand();
        var manager = NewManager();
        var scarab = Standing(manager, 8f, 8f);
        var far = new StubTarget(StubTarget.EyeAt(new Vector3(8f + GiantScarabConfig.NoticeRangeBlocks * 3f, 1f, 8f)));
        scarab.TakeDamage(1);
        RunUntil(manager, chunks, [far], GiantScarabConfig.HurtMemorySeconds * 0.5f, () => false, night: 0f);
        Assert.False(scarab.IsBurrowing, "it does not dig in mid-fight");
    }

    [Fact]
    public void AMirrorToldTheBurrowKnowsItIsGoneOnceItHasDugIn()
    {
        var manager = NewManager();
        var mirror = Standing(manager, 20f, 8f);

        // The burrow is a counted clip: a mirror that replays it knows it is digging in and when it is gone
        mirror.MirrorAttackCount(0);
        mirror.MirrorAttackCount(GiantScarab.BurrowAction);
        Assert.True(mirror.Animation.IsPlaying(GiantScarab.BurrowClip));
        Assert.True(mirror.IsBurrowing);
        Assert.False(mirror.HasStrayed);
        for (var t = 0f; t < 3f; t += Dt) mirror.AnimateMirror(Dt);
        Assert.True(mirror.HasStrayed);
        Assert.False(mirror.ShowsHealthbar);
    }
}
