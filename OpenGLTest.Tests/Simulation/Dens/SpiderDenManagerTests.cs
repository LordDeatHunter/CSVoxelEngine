using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Crawlers;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.Simulation.Dens;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Dens;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Dens;

/// <summary>
/// The living den (<see cref="SpiderDenManager"/>): a hatch brings out its rolled count of spiders; a landing bursts the
/// sacs under the feet only from a real drop; a player in a den bursts nearby sacs only on a passing roll and an
/// immune one wakes nothing; the broodmother rises only past the miniboss grace, never twice, and after her death only
/// once her cooldown has run, a cooldown that survives a save; and a cave spawn inside a den is mostly a spider.
/// </summary>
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

    private void SetCell(int x, int y, int z, ushort id) => _chunks.Chunks[Vector3.Zero].SetBlockRaw(x, y, z, id, 0);

    private static StubTarget InDen(float x = 8.5f, float z = 8.5f) => new(StubTarget.EyeAt(new Vector3(x, 1f, z)));

    // One den check: a whole CheckSeconds step at lighting time `now`, bursting through the returned list
    private List<Vector3> Check(double now, params IMobTarget[] targets)
    {
        var burst = new List<Vector3>();
        _dens.Update(SpiderDenConfig.CheckSeconds, _chunks, targets, now, (cell, _) => burst.Add(cell));
        return burst;
    }

    [Fact]
    public void AHatchBringsOutItsCountOfSpiders()
    {
        _caps.WorldTime = 0;
        var hatched = _dens.Hatch(new Vector3(5, 1, 5), new HatchProfile(Spider.EntityName, 2, 2));
        Assert.Equal(2, hatched);
        Assert.Equal(2, Spiders(broodmother: false));
        Assert.True(ContentRegistry.RequireBlock("spider_egg_sac").Hatch is { Min: >= 1 } hatch && hatch.Max >= hatch.Min);
    }

    [Fact]
    public void ALandingBurstsTheSacsUnderTheFeetOnlyFromARealDrop()
    {
        SetCell(4, 1, 4, _sac);
        var burst = new List<Vector3>();
        var feet = new Vector3(4.5f, 1f, 4.5f);
        _dens.NoteLanding(_chunks, feet, SpiderDenConfig.SacTrampleDrop * 0.5f, burst.Add);
        Assert.Empty(burst);
        _dens.NoteLanding(_chunks, feet, SpiderDenConfig.SacTrampleDrop + 1f, burst.Add);
        Assert.Equal([new Vector3(4, 1, 4)], burst);
    }

    [Fact]
    public void ANearbySacBurstsOnlyOnAPassingRollAndAnImmuneVisitorWakesNothing()
    {
        SetCell(9, 1, 9, _sac);
        _dens.Roll = static () => 0.999f;
        Assert.Empty(Check(0, InDen()));
        _dens.Roll = static () => 0f;
        Assert.Empty(Check(0, new StubTarget(StubTarget.EyeAt(new Vector3(8.5f, 1f, 8.5f))) { IsFlying = true }));
        Assert.Equal([new Vector3(9, 1, 9)], Check(0, InDen()));
        // A sac out of reach never bursts
        SetCell(9, 1, 9, BlockType.Air);
        SetCell(15, 1, 15, _sac);
        Assert.Empty(Check(0, InDen(2.5f, 2.5f)));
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

    [Fact]
    public void ACaveSpawnInsideADenIsMostlyASpiderWhateverTheCave()
    {
        var crystal = CaveBiome.Crystal;
        var own = CaveSpawnRules.KindFor(crystal, 0.5f, spiders: true);
        Assert.NotEqual(Spider.EntityName, own);
        Assert.Equal(Spider.EntityName, CaveSpawnRules.KindFor(crystal, 0.5f, spiders: true, inDen: true));
        // Past the den's share the cave rolls as anywhere else
        Assert.Equal(CaveSpawnRules.KindFor(crystal, 0.9999f, spiders: true),
            CaveSpawnRules.KindFor(crystal, 0.99999f, spiders: true, inDen: true));
        Assert.Equal(own, CaveSpawnRules.KindFor(crystal, 0.5f, spiders: false, inDen: true));
    }
}
