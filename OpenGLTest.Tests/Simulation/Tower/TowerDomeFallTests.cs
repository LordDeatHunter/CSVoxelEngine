using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Scenes;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Tower;

/// <summary>The end of a defeated tower's forcefield (<see cref="TowerDomeFalls"/>).</summary>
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
}
