using System;
using System.Linq;
using VoxelEngine.Effects.Tower;
using VoxelEngine.Particles.Sprites;
using VoxelEngine.Simulation.Tower;
using Xunit;

namespace VoxelEngine.Tests.Effects.Tower;

/// <summary>
/// The show of a tower's roof altar: the ritual's stages come in order and grow to the king's arrival
/// (<see cref="AltarRitual"/>), and an altar plays what its record says (<see cref="AltarRitualEffects"/>): waiting, in
/// ritual, and one arrival as it turns awake, on a client's mirror as on the authoritative side and never on a server.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class AltarRitualTests : IDisposable
{
    private const float Dt = 1f / 30f;

    private World? _world;

    public AltarRitualTests() => TestContent.EnsureLoaded();

    public void Dispose()
    {
        _world?.SaveAndDispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    [Fact]
    public void TheSignsLightOneByOneThenDustGathersAndTheColumnAndLightGrowToTheArrival()
    {
        Assert.Equal(0, AltarRitual.SignsLit(0f));
        var (lit, column, light) = (0, 0f, 0f);
        for (var p = 0f; p <= 1f; p += 0.01f)
        {
            Assert.InRange(AltarRitual.SignsLit(p), lit, lit + 1);
            Assert.True(AltarRitual.Column(p) >= column && AltarRitual.Light(p) >= light);
            (lit, column, light) = (AltarRitual.SignsLit(p), AltarRitual.Column(p), AltarRitual.Light(p));
            // The column waits for the last sign
            if (column > 0f) Assert.Equal(AltarRitualConfig.Tablets, lit);
        }
        Assert.Equal(1f, AltarRitual.Column(1f));
        Assert.Equal(1f, AltarRitual.Light(1f));
    }

    [Fact]
    public void WhatIsCalledToTheAltarHasArrivedBeforeTheKing()
    {
        var left = (1f - AltarRitualConfig.GatherUntil) * MobConfig.SkeletonKingRitualSeconds;
        foreach (var kind in new[] { "bone_dust", "soul_wisp" })
            Assert.True(SpriteParticleRegistry.Require(kind).Life.Y <= left, kind);
        Assert.Equal(0f, AltarRitual.Gathering(1f));
        Assert.True(AltarRitual.Gathering(0.5f) > AltarRitual.Gathering(0.2f));
    }

    // A world with one tower whose roof altar stands by the camera
    private TowerRecord TowerAtTheCamera(bool serverMode = false)
    {
        WorldSeed.Apply(WorldSeed.Default);
        _world = new World(null!, null!, null!, null!, null!, null!, null, null, serverMode: serverMode, clientMode: !serverMode);
        var eye = _world.Camera.Position;
        var (x, z) = ((int)MathF.Floor(eye.X) + 4, (int)MathF.Floor(eye.Z));
        var probe = TowerRecord.FromSite(TowerSiteFixture.SiteAt(x, z, 0, WorldGenerationConfig.TowerMinRadius, 3, 0));
        var ground = (int)MathF.Floor(eye.Y) - probe.AltarCell.Y;
        return _world.Towers.Track(TowerRecord.FromSite(
            TowerSiteFixture.SiteAt(x, z, ground, WorldGenerationConfig.TowerMinRadius, 3, 0)));
    }

    private void Play(float seconds)
    {
        for (var t = 0f; t < seconds; t += Dt)
        {
            _world!.Ambient.UpdateSprites(Dt);
            _world.Ambient.UpdateBossEffects(Dt);
        }
    }

    private int Live(string kind) => _world!.Ambient.Sprites.Particles.Count(p => p.Kind.Name == kind);

    [Fact]
    public void AnAltarWaitsPerformsAndGreetsTheKingOnce()
    {
        var record = TowerAtTheCamera();
        Play(2f);
        Assert.True(Live("soul_mote") > 0, "a sealed altar shows nothing");
        Assert.Equal(0, _world!.Ambient.Sprites.HeldCount);

        // Its tablets hover once every floor is open
        foreach (var floor in record.Floors) floor.DoorOpen = true;
        Play(0.5f);
        var waiting = _world.Ambient.Sprites.HeldCount;
        Assert.True(waiting >= AltarRitualConfig.Tablets);

        // The mirror is told only that the ritual runs, so the show keeps its own time
        record.AltarState = TowerAltarState.Ritual;
        Play(MobConfig.SkeletonKingRitualSeconds * 0.6f);
        Assert.True(Live("bone_dust") > 0 && Live("soul_wisp") > 0);
        Assert.True(_world.Ambient.Sprites.HeldCount > waiting);
        Assert.Equal(0, Live("soul_flare"));

        record.AltarState = TowerAltarState.Awake;
        Play(Dt * 2f);
        Assert.Equal(1, Live("soul_flare"));
        Play(4f);
        Assert.Empty(_world.Ambient.Sprites.Sprites());
    }

    [Fact]
    public void AKingAlreadyUpWhenTheTowerComesIntoViewIsNotGreeted()
    {
        TowerAtTheCamera().AltarState = TowerAltarState.Awake;
        Play(0.5f);
        Assert.Empty(_world!.Ambient.Sprites.Sprites());
    }

    [Fact]
    public void AServerPlaysNothing()
    {
        TowerAtTheCamera(serverMode: true).AltarState = TowerAltarState.Ritual;
        Play(1f);
        Assert.Empty(_world!.Ambient.Sprites.Sprites());
    }
}
