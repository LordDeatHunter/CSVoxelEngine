using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.WorldGen.Dens;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Dens;

/// <summary>The living den (<see cref="SpiderDenManager"/>).</summary>
public sealed class SpiderDenManagerTests
{
    // A den laid over the test floor: its heart on the floor cell (8, 1, 8)
    private static readonly DenSite Den = new(0, 0, 8, 3, 8, 7f, 7f, 4f, 1, 0x5D1DUL, []);

    private readonly ChunkManager _chunks;
    private readonly MobCaps _caps = new();
    private readonly CaveMobManager _caveMobs;
    private readonly SpiderDenManager _dens;
    private readonly ushort _sac;

    public SpiderDenManagerTests()
    {
        TestContent.EnsureLoaded();
        _chunks = MobTestWorld.Floor(ContentRegistry.RequireBlock("stone").Id);
        _caveMobs = new CaveMobManager(null, null, null, _caps, EntityRegistry.Require(Spider.EntityName),
            EntityRegistry.Require(Spider.BroodmotherEntityName));
        _dens = new SpiderDenManager(_caveMobs, _caps, point => Den.Encloses(point) ? Den : null);
        _sac = ContentRegistry.RequireBlock("spider_egg_sac").Id;
    }

    private int Spiders(bool broodmother) =>
        _caveMobs.Mobs.Count(m => m is Spider { IsDead: false } s && s.IsBroodmother == broodmother);

    private static StubTarget InDen(float x = 8.5f, float z = 8.5f) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    // One den check: a whole CheckSeconds step at lighting time `now`, bursting through the returned list
    private List<Vector3> Check(double now, params IMobTarget[] targets)
    {
        var burst = new List<Vector3>();
        _dens.Update(SpiderDenConfig.CheckSeconds, _chunks, targets, now, (cell, _) => burst.Add(cell));
        return burst;
    }

    [Fact]
    public void TheBroodmotherRisesPastTheGraceOnceAndAfterHerDeathOnlyWhenTheCooldownRan()
    {
        var early = MobConfig.MinibossGraceSeconds * 0.5;
        _caps.WorldTime = early;
        Check(early, InDen());
        Assert.Equal(0, Spiders(broodmother: true));

        var now = MobConfig.MinibossGraceSeconds + 10;
        _caps.WorldTime = now;
        Check(now, InDen());
        Check(now, InDen());
        Assert.Equal(1, Spiders(broodmother: true));

        var mother = _caveMobs.Mobs.OfType<Spider>().Single(s => s.IsBroodmother);
        mother.TakeDamage(100000);
        Check(now, InDen());
        Assert.Equal(now, _dens.KilledAt(Den.CellX, Den.CellZ));
        // The corpse goes once its death has played (the manager's own update does it in the game)
        Assert.True(_caveMobs.Remove(mother));

        // A save and a load later the den still remembers her death
        var restored = new SpiderDenManager(_caveMobs, _caps, point => Den.Encloses(point) ? Den : null);
        restored.Restore(_dens.Capture());
        Assert.Equal(now, restored.KilledAt(Den.CellX, Den.CellZ));

        var tooSoon = now + SpiderDenConfig.BroodmotherRespawnSeconds * 0.5;
        restored.Update(SpiderDenConfig.CheckSeconds, _chunks, [InDen()], tooSoon, (_, _) => { });
        Assert.Equal(0, Spiders(broodmother: true));
        var later = now + SpiderDenConfig.BroodmotherRespawnSeconds + 1;
        _caps.WorldTime = later;
        restored.Update(SpiderDenConfig.CheckSeconds, _chunks, [InDen()], later, (_, _) => { });
        Assert.Equal(1, Spiders(broodmother: true));
    }
}
