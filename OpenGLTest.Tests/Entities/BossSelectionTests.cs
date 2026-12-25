using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Entities.Sandworms;
using VoxelEngine.Entities.Slimes;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>Which boss the HUD's boss bar shows: a living boss only, the nearest one, with its health share.</summary>
public sealed class BossSelectionTests
{
    public BossSelectionTests() => TestContent.EnsureLoaded();

    private static Sandworm Worm(float x) => new(EntityRegistry.Require("sandworm"), new Vector3(x, 0f, 0f));

    [Fact]
    public void OrdinaryMobsNeverShowABar()
    {
        var mobs = new List<Mob> { new Slime(EntityRegistry.Require("slime"), Vector3.Zero) };
        Assert.Null(BossSelection.Nearest(mobs, Vector3.Zero));
    }

    [Fact]
    public void TheNearestLivingBossWinsAndItsShareFollowsItsHealth()
    {
        var near = Worm(5f);
        var far = Worm(50f);
        near.TakeDamage(near.MaxHealth / 2);

        var bar = BossSelection.Nearest(new List<Mob> { far, near }, Vector3.Zero);

        Assert.NotNull(bar);
        Assert.Equal(near.Type.DisplayName, bar!.Value.Name);
        Assert.Equal(near.Health / (float)near.MaxHealth, bar.Value.Share);
        Assert.True(bar.Value.Share < 1f);
    }

    [Fact]
    public void ABossOfSeveralPoolsShowsWhatIsLeftOfEachAndAnyOtherShowsOneBar()
    {
        Assert.Null(BossSelection.Nearest(new List<Mob> { Worm(5f) }, Vector3.Zero)!.Value.Parts);

        var bloom = new OldBloom(EntityRegistry.Require(OldBloom.EntityName), new Vector3(5f, 0f, 0f));
        bloom.Wake(1);
        bloom.Open = true;
        bloom.TakeDamage(bloom.ScaleDamage(bloom.MaxHealth, bloom.Position + OldBloom.HeartSide(2) * 4f));
        var bar = BossSelection.Nearest(new List<Mob> { bloom }, Vector3.Zero);
        Assert.Equal(new[] { 1f, 1f, 0f }, bar!.Value.Parts!);
    }

    [Fact]
    public void ADyingBossHidesTheBar()
    {
        var worm = Worm(5f);
        worm.BeginDying();
        Assert.Null(BossSelection.Nearest(new List<Mob> { worm }, Vector3.Zero));
    }

    [Fact]
    public void ABosssMusicIsHeardWhileItFightsAndOneThatFightsDrownsOutOneAsleep()
    {
        static EntityType With(string? music) =>
            new()
            {
                Name = "singer", DisplayName = "Singer", MaxHealth = 10, Music = music,
                Model = EntityRegistry.Require("slime").Model, ModelPath = EntityRegistry.Require("slime").ModelPath,
            };
        var asleep = new Singer(With("lullaby"), new Vector3(3f, 0f, 0f), fights: false);
        var fighting = new Singer(With("battle"), new Vector3(9f, 0f, 0f), fights: true);
        var mute = new Singer(With(null), new Vector3(1f, 0f, 0f), fights: true);

        Assert.Null(BossSelection.MusicNear(new List<Mob> { mute }, Vector3.Zero));
        Assert.Equal(("lullaby", false), BossSelection.MusicNear(new List<Mob> { mute, asleep }, Vector3.Zero));
        Assert.Equal(("battle", true), BossSelection.MusicNear(new List<Mob> { asleep, mute, fighting }, Vector3.Zero));
        fighting.BeginDying();
        Assert.Equal(("lullaby", false), BossSelection.MusicNear(new List<Mob> { asleep, fighting }, Vector3.Zero));
    }

    [Fact]
    public void ABossOutOfReachIsNotHeardButItsMusicIsKnownAhead()
    {
        const float range = 20f;
        var boss = new RangedBoss(EntityRegistry.ByName.Values.First(type => type.Music != null), Vector3.Zero, range);
        var mobs = new List<Mob> { boss };

        Assert.Equal((boss.Type.Music!, true), BossSelection.MusicNear(mobs, new Vector3(range - 1f, 0f, 0f)));
        Assert.Equal((boss.Type.Music!, false), BossSelection.MusicNear(mobs, new Vector3(range + 1f, 0f, 0f)));
    }

    [Fact]
    public void ABossBarRespectsItsRange()
    {
        const float range = 20f;
        var boss = new RangedBoss(EntityRegistry.Require("slime"), new Vector3(range - 1f, 0f, 0f), range);
        Assert.NotNull(BossSelection.Nearest(new List<Mob> { boss }, Vector3.Zero));
        Assert.Null(BossSelection.Nearest(new List<Mob> { boss }, new Vector3(-2f, 0f, 0f)));

        // A boss beyond its range never hides one still within reach, and an unlimited boss (the sandworm) shows
        // however far away it is.
        var worm = Worm(10_000f);
        var bar = BossSelection.Nearest(new List<Mob> { boss, worm }, new Vector3(-2f, 0f, 0f));
        Assert.NotNull(bar);
        Assert.Equal(worm.Type.DisplayName, bar!.Value.Name);
    }

    /// <summary>A boss whose bar shows only within <c>range</c> blocks of the viewer.</summary>
    private sealed class RangedBoss(EntityType type, Vector3 position, float range) : Statue(type, position)
    {
        public override bool IsBoss => true;
        public override float BossBarRange => range;
    }

    /// <summary>A boss that fights or sleeps.</summary>
    private sealed class Singer(EntityType type, Vector3 position, bool fights) : Statue(type, position)
    {
        public override bool IsBoss => fights;
    }

    private abstract class Statue(EntityType type, Vector3 position) : Mob(type, position)
    {
        public override float BodyHalfExtent => 0.5f;
        public override float BodyHalfHeight => 0.5f;
        public override float HeadAboveCenter => 0.5f;
        public override Vector3 Velocity => Vector3.Zero;
        public override void Shove(Vector3 direction, float speed) { }
        protected override void SetVelocity(Vector3 velocity) { }
    }
}
