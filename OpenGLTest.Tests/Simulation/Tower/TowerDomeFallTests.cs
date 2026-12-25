using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Tower;

/// <summary>
/// The end of a defeated tower's forcefield (<see cref="TowerDomeFalls"/>): the king dies in peace first, everybody at the
/// tower is taken to watch, and the collapse waits for the whole of it and for the trembling that goes on after the scene, the
/// same with nobody there, after everybody left the scene, after a reload and on a client's mirror of its clock.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TowerDomeFallTests
{
    private const float Dt = 0.05f;

    private readonly ChunkManager _chunks;
    private readonly SceneStage _stage = new();
    private readonly SkeletonManager _skeletons;

    public TowerDomeFallTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        _skeletons = new SkeletonManager(EntityRegistry.Require(Skeleton.EntityName));
    }

    private TowerManager Towers() => new(new TowerBlockWriter(_chunks, new FluidManager(), new LeafDecayManager(),
        new FallingBlockManager(), null), (_, _) => null, _stage);

    private static TowerRecord Tower(TowerManager towers) =>
        towers.Track(TowerRecord.FromSite(TowerSiteFixture.SiteOf(WorldGenerationConfig.TowerMinRadius, 3, 0)));

    private static StubTarget Standing(TowerRecord tower, float outward, float y) =>
        new(StubTarget.EyeAt(new Vector3(tower.CenterX + 0.5f + outward, y, tower.CenterZ + 0.5f)));

    private void Tick(TowerManager towers, IReadOnlyList<IMobTarget> targets)
    {
        _stage.Update(Dt, targets);
        towers.Update(Dt, _chunks, _skeletons, targets, null, null);
    }

    // Ticks until the collapse begins and returns how long that took
    private float UntilCollapse(TowerManager towers, TowerRecord record, IReadOnlyList<IMobTarget> targets)
    {
        for (var t = 0f; t < TowerSceneConfig.EndSeconds + 5f; t += Dt)
        {
            if (record.Collapse != null) return t;
            Tick(towers, targets);
        }
        Assert.Fail("the tower never began to collapse");
        return 0f;
    }

    [Fact]
    public void TheCollapseWaitsForTheSceneAndForTheTremblingAfterIt()
    {
        var towers = Towers();
        var record = Tower(towers);
        var ground = record.Floors[0].BottomY + 1f;
        var onRoof = Standing(record, 3f, record.Floors[^1].TopY + 1f);
        var inside = Standing(record, 2f, ground);
        var beside = Standing(record, record.OuterRadius + 6f, ground);
        var dead = Standing(record, 3f, ground);
        dead.IsDead = true;
        var far = Standing(record, record.OuterRadius + 300f, ground);
        var below = Standing(record, 0f, ground - 200f);
        IMobTarget[] targets = [onRoof, inside, beside, dead, far, below];

        towers.MarkDefeated(record);
        Tick(towers, targets);
        Assert.All(new[] { onRoof, inside, beside }, viewer => Assert.True(viewer.InScene && viewer.IsImmune));
        Assert.All(new[] { dead, far, below }, other => Assert.False(other.InScene));

        while (onRoof.InScene)
        {
            Assert.Null(record.Collapse);
            Tick(towers, targets);
        }
        Assert.All(targets, target => Assert.False(target.InScene));
        // The viewers are back with their own eyes for the whole of the delay
        Assert.Equal(MobConfig.TowerCollapseDelaySeconds, UntilCollapse(towers, record, targets), 3f * Dt);
    }

    [Fact]
    public void WithNobodyThereAndAfterEverybodySkippedItEndsTheSame()
    {
        var watched = Towers();
        var record = Tower(watched);
        IMobTarget[] targets = [Standing(record, 3f, record.Floors[^1].TopY + 1f)];
        watched.MarkDefeated(record);
        Tick(watched, targets);
        Assert.True(targets[0].InScene);
        _stage.Skip(targets[0]);
        Assert.False(targets[0].InScene);
        var skipped = UntilCollapse(watched, record, targets);

        var empty = Towers();
        var alone = Tower(empty);
        empty.MarkDefeated(alone);
        Tick(empty, []);
        Assert.Equal(skipped, UntilCollapse(empty, alone, []), 3);
    }

    [Fact]
    public void TheKingDiesInPeaceBeforeItBegins()
    {
        var towers = Towers();
        var record = Tower(towers);
        var kings = new SkeletonKingManager(EntityRegistry.Require(SkeletonKing.EntityName));
        var home = record.KingHome;
        var king = kings.Spawn(home.Feet + Vector3.UnitY, home)!;
        record.AltarState = TowerAltarState.Awake;
        king.TakeDamage(king.Health);
        towers.UpdateAltars(Dt, kings, null);
        Assert.True(record.BossDefeated);

        // For as long as he is still falling the altar stays dark
        for (var i = 0; i < 20; i++)
        {
            Tick(towers, []);
            towers.UpdateAltars(Dt, kings, null);
            Assert.Null(record.DomeSeconds);
        }

        // Nothing is left of him
        towers.UpdateAltars(Dt, new SkeletonKingManager(EntityRegistry.Require(SkeletonKing.EntityName)), null);
        Tick(towers, []);
        Assert.NotNull(record.DomeSeconds);
    }

    [Theory]
    [InlineData(TowerSceneConfig.ShowSeconds * 0.5f)]
    [InlineData(TowerSceneConfig.ShowSeconds + MobConfig.TowerCollapseDelaySeconds * 0.5f)]
    public void AReloadInTheSceneOrTheTremblingGoesOnWhereItWasAndStillCollapses(float savedAt)
    {
        Assert.True(TowerPlacement.TryFindNearest(0, 0, 4, out var site));
        var towers = Towers();
        var record = towers.Track(TowerRecord.FromSite(site));
        towers.MarkDefeated(record);
        while (!(record.DomeSeconds >= savedAt)) Tick(towers, []);

        var saved = StationSaveCodec.TryParse(StationSaveCodec.ToBytes(new StationSaveData { Towers = towers.Capture() }))!.Towers;
        var reloaded = Towers();
        Assert.Equal(0, reloaded.Restore(saved));
        var back = reloaded.Records.Single();
        Assert.Equal(record.DomeSeconds, back.DomeSeconds);
        Assert.Null(back.Collapse);
        var viewer = Standing(back, 3f, back.Floors[^1].TopY + 1f);
        var rest = UntilCollapse(reloaded, back, [viewer]);
        Assert.Equal(TowerSceneConfig.EndSeconds - record.DomeSeconds!.Value, rest, 3f * Dt);
        // The scene is over for good; nobody is pulled out of the game for the rest of it
        Assert.False(viewer.InScene);
    }

    [Fact]
    public void AMirrorsClockRunsOnByItselfAndFollowsItsServer()
    {
        static void Send(TowerManager from, TowerManager to)
        {
            using var writer = new PacketWriter(NetMessage.StationState);
            from.WriteNet(writer);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.StationState, reader.Message);
            to.ReadNet(reader);
        }

        var server = Towers();
        var record = Tower(server);
        var client = new TowerManager(null);
        Send(server, client);
        Assert.Null(client.Records.Single().DomeSeconds);

        server.MarkDefeated(record);
        Tick(server, []);
        Send(server, client);
        for (var i = 0; !record.IsDueToFall; i++)
        {
            var before = client.Records.Single().DomeSeconds!.Value;
            Tick(server, []);
            client.AnimateMirrors(Dt);
            if (i % 7 == 0) Send(server, client);
            var shown = client.Records.Single();
            Assert.True(shown.DomeSeconds > before || shown.IsDueToFall, "the mirror's clock jumped back or stood still");
            Assert.Equal(record.DomeSeconds!.Value, shown.DomeSeconds!.Value, 0.3f);
            if (i % 40 != 0) continue;

            // One who joins now is where everybody is
            var late = new TowerManager(null);
            Send(server, late);
            Assert.Equal(record.DomeSeconds!.Value, late.Records.Single().DomeSeconds!.Value, TowerSceneConfig.ClockStepSeconds + 0.01f);
        }

        // Nobody's copy of a tower that fell trembles again
        Send(server, client);
        Assert.True(client.Records.Single().IsDueToFall);
    }
}
