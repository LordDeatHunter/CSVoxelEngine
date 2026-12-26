using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Particles.Sprites;
using Xunit;

namespace VoxelEngine.Tests.Particles.Sprites;

/// <summary>
/// The look of a bow's shot (<see cref="ChargedShotTrails"/>): in the look of the bow that shot it, as dense at any frame
/// rate, clear in front of the archer, with one burst at its end, and all of it growing with the draw
/// (<see cref="ShotIntensity"/>) up to a full draw's; a throw or a mob's missile has none.
/// </summary>
public sealed class ChargedShotTrailsTests
{
    private const float Speed = 50f;

    public ChargedShotTrailsTests() => TestContent.EnsureLoaded();

    private static ThrownProjectile Arrow(string bow, float draw = 1f) => Arrow(ContentRegistry.RequireItem(bow).Id, draw);

    private static ThrownProjectile Arrow(ushort bowId, float draw = 1f) =>
        new(ContentRegistry.RequireItem("flint_arrow").Id, Vector3.Zero, new Vector3(Speed, 0f, 0f), 0f, 1f, gravityScale: 0f)
        {
            Draw = draw,
            BowId = bowId,
        };

    // Flies the arrow straight for a time, then takes it out of the world. The system is never updated, so nothing it was
    // given dies and the counts are of all that was shed.
    private static List<SpriteParticle> Fly(ThrownProjectile arrow, float seconds, int steps, bool end = true)
    {
        var system = new SpriteParticleSystem();
        var trails = new ChargedShotTrails(system);
        trails.Update([arrow], Vector3.Zero);
        for (var i = 1; i <= steps; i++)
        {
            arrow.MirrorSetState(new Vector3(Speed * seconds * i / steps, 0f, 0f), arrow.Velocity);
            trails.Update([arrow], Vector3.Zero);
        }
        if (end)
        {
            trails.Update([], Vector3.Zero);
            trails.Update([], Vector3.Zero);
        }
        return [.. system.Particles];
    }

    private static int Count(List<SpriteParticle> particles, string kind) => particles.Count(p => p.Kind.Name == kind);

    [Fact]
    public void EveryDrawnShotLeavesATrailAndOneNoBowDrewLeavesNone()
    {
        Assert.NotEmpty(Fly(Arrow("bow"), 0.2f, 12));
        Assert.NotEmpty(Fly(Arrow("bow", draw: 0.4f), 0.2f, 12));
        Assert.Empty(Fly(Arrow("bow", draw: 0f), 0.2f, 12));
    }

    [Fact]
    public void EverythingInATrailGrowsWithTheDrawAndTheFullDrawIsAStepAboveTheLastBit()
    {
        const int steps = 90;
        var last = ShotIntensity.Of(0.1f);
        var widest = 0f;
        for (var i = 1; i < steps; i++)
        {
            var next = ShotIntensity.Of(0.1f + 0.9f * i / steps);
            Assert.True(next.Strength > last.Strength);
            Assert.True(next.StreakEvery < last.StreakEvery && next.CurlEvery < last.CurlEvery);
            Assert.True(next.Size > last.Size && next.Opacity > last.Opacity && next.Helix > last.Helix);
            Assert.True(next.Ring >= last.Ring && next.Chips >= last.Chips);
            widest = MathF.Max(widest, next.Strength - last.Strength);
            last = next;
        }

        var full = ShotIntensity.Of(1f);
        Assert.True(full.Strength - last.Strength > widest);
        Assert.True(full.Ring > last.Ring && full.Chips > last.Chips);
        // A weak draw opens no ring and throws no chips
        Assert.Equal(0f, ShotIntensity.Of(0.2f).Ring);
        Assert.Equal(0, ShotIntensity.Of(0.2f).Chips);
    }

    [Fact]
    public void AFullDrawHasEveryPieceOfTheTrailAtItsOwnSizeAndAWeakerOneFewerAndFainter()
    {
        const float seconds = 0.4f;
        // One update over the whole flight, so the steps are counted exactly
        var full = Fly(Arrow("bow"), seconds, 1);
        Assert.Equal(ChargedShotTrails.Steps(0f, Speed * seconds, ParticleConfig.ShotStreakEvery).Count(), Count(full, ShotLook.Air.Streak));
        Assert.Equal(ChargedShotTrails.Steps(0f, Speed * seconds, ParticleConfig.ShotCurlEvery).Count(), Count(full, ShotLook.Air.Curl));
        Assert.Equal(ParticleConfig.ShotBurstChips, Count(full, ShotLook.Air.Chips));
        Assert.All(full, p => Assert.Equal((1f, 1f), (p.Size, p.Opacity)));

        var half = Fly(Arrow("bow", draw: 0.5f), seconds, 1);
        Assert.InRange(Count(half, ShotLook.Air.Curl), 1, Count(full, ShotLook.Air.Curl) - 1);
        Assert.All(half, p => Assert.True(p.Size < 1f && p.Opacity < 1f));
        var barely = Fly(Arrow("bow", draw: 0.12f), seconds, 1);
        Assert.True(barely.Count < half.Count && half.Count < full.Count);
        Assert.Equal(0, Count(barely, ShotLook.Air.Flash));
    }

    [Fact]
    public void EveryBowsShotFliesInItsOwnLookAndAnUnknownBowsInThePlainOne()
    {
        var bows = ItemRegistry.All.Where(item => item.Bow != null).ToList();
        Assert.NotEmpty(bows);
        // No two bows look alike
        Assert.Equal(bows.Count, bows.Select(item => item.Bow!.FullDraw).Distinct().Count());
        foreach (var bow in bows)
            AssertFliesIn(bow.Bow!.FullDraw, Fly(Arrow(bow.Id), 0.2f, 12));
        AssertFliesIn(ShotLook.Air, Fly(Arrow((ushort)0), 0.2f, 12));
    }

    private static void AssertFliesIn(ShotLook look, List<SpriteParticle> particles)
    {
        string[] parts = [look.Streak, look.Curl, look.Flash, look.Burst, look.Chips];
        Assert.Equal(parts.Distinct().Order(), particles.Select(p => p.Kind.Name).Distinct().Order());
    }

    [Fact]
    public void TheTrailIsAsDenseAtAnyFrameRate()
    {
        var smooth = Fly(Arrow("bow"), 0.4f, 60);
        var coarse = Fly(Arrow("bow"), 0.4f, 7);
        Assert.InRange(Count(smooth, ShotLook.Air.Streak) - Count(coarse, ShotLook.Air.Streak), -1, 1);
        Assert.InRange(Count(smooth, ShotLook.Air.Curl) - Count(coarse, ShotLook.Air.Curl), -1, 1);
    }

    [Fact]
    public void NothingHangsInFrontOfTheArcherAndTheShotEndsInOneBurst()
    {
        var flown = Fly(Arrow("bow"), 0.3f, 18, end: false);
        Assert.All(flown, p => Assert.True(p.Position.X >= ParticleConfig.ShotTrailClear * 0.9f));
        Assert.Equal(1, Count(flown, ShotLook.Air.Flash));
        Assert.Equal(0, Count(flown, ShotLook.Air.Burst));

        var ended = Fly(Arrow("bow"), 0.3f, 18);
        Assert.Equal(1, Count(ended, ShotLook.Air.Burst));
    }

    [Fact]
    public void ArrowsOfOneVolleyShareTheRing()
    {
        var system = new SpriteParticleSystem();
        new ChargedShotTrails(system).Update([Arrow("antler_bow"), Arrow("antler_bow")], Vector3.Zero);
        Assert.Single(system.Particles);
    }

    [Fact]
    public void ABowNamingAnUnknownParticleIsRefused()
    {
        var bow = ContentRegistry.RequireItem("bow");
        ItemDefinition.BowDefinition Definition(string burst) => new()
        {
            Ammo = "item/flint_arrow", Speed = 50f, Damage = 10f,
            String = new ItemDefinition.BowStringDefinition { Top = [28, 2], Bottom = [2, 28] },
            FullDraw = new ItemDefinition.BowFullDrawDefinition { Burst = burst },
        };

        var profile = BowParser.Parse(Definition("silk_burst"), UsePose.Bow, bow.TexturePath, "items/x.json")!;
        Assert.Equal(ShotLook.Air with { Burst = "silk_burst" }, profile.FullDraw);
        var error = Assert.Throws<InvalidOperationException>(() =>
            BowParser.Parse(Definition("fireworks"), UsePose.Bow, bow.TexturePath, "items/x.json"));
        Assert.Contains("items/x.json", error.Message);
    }
}
