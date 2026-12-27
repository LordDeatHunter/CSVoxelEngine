using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.CaveMobs;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>
/// Fire and water spells against the creatures of hell, on a server: fire glances off what stands fire and hurts any
/// other mob, a bolt of fire sent back at one glances off too, and water hits a magmaborn harder than a mob it does
/// nothing special to and leaves it soaked, which its players see.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ElementWeaknessTests : IDisposable
{
    private readonly CastingServer _s = new();
    private readonly NetworkClient _client;
    private readonly ServerPlayer _mage;

    public ElementWeaknessTests()
    {
        (_client, _mage) = _s.Mage("Mage");
        _mage.Creative = true;
    }

    public void Dispose()
    {
        _client.Dispose();
        _s.Dispose();
    }

    // The one mob of the kind, four blocks ahead, every other cleared first
    private Mob Lone(string kind)
    {
        _s.ClearMobs();
        _s.TickFor(1.5);
        _s.Spawn(_mage, 4f, entity: kind);
        return _s.World.Mobs.Last(m => m.Type.Name == kind && !m.IsDead);
    }

    // Health the mob loses to a spell held on it for a dozen ticks
    private int LostTo(string heart, Mob mob)
    {
        CastingServer.Bind(_mage, $"{heart}:_,_,_,_");
        var before = mob.Health;
        for (var i = 0; i < 12 && !mob.IsDead; i++)
        {
            Assert.Equal(CastVerdict.Cast, _s.Cast(_mage, mob.SightOrigin));
            _s.Tick(SpellConfig.ChannelTickSeconds);
        }
        _mage.Context.Channel.Stop();
        return before - mob.Health;
    }

    [Fact]
    public void FireGlancesOffWhatStandsFireAndHurtsAnyOther()
    {
        Assert.True(LostTo("fire", Lone("goblin")) > 0);
        foreach (var kind in new[] { "hellbrute", "magmaborn" })
            Assert.Equal(0, LostTo("fire", Lone(kind)));
    }

    [Fact]
    public void WaterHitsAMagmabornHarderAndLeavesItSoakedForItsPlayersToSee()
    {
        var plain = LostTo("water", Lone("hellbrute"));
        var magmaborn = Lone("magmaborn");
        var scalded = LostTo("water", magmaborn);
        Assert.True(scalded > plain, $"water took {scalded} off a magmaborn and {plain} off a hellbrute");
        Assert.True(MobWater.IsSoaked(magmaborn));

        var soaked = StatusEffectRegistry.Require(MobWater.SoakedEffect);
        _s.TickUntil(() => _s.InboxOf(_client).Entities.Any(e => (e.Effects & soaked.Bit) != 0),
            "the client saw the magmaborn soaked");
    }

    [Fact]
    public void FrostHitsTheMagmaElementalHarderAndNoOtherElementDoes()
    {
        SpellTraits Spell(string heart)
        {
            Assert.True(SpellCircle.TryParse($"{heart}:_,_,_,_", out var circle));
            Assert.True(CircleCompiler.TryCompile(circle, out var reading, out _));
            return SpellTraits.Of(reading);
        }

        var boss = Lone(MagmaElemental.EntityName);
        var yeti = Lone("yeti");
        Assert.True(FormWorld.WeaknessFactor(Spell("frost"), boss) > 1f);
        Assert.Equal(1f, FormWorld.WeaknessFactor(Spell("frost"), yeti));
        Assert.Equal(1f, FormWorld.WeaknessFactor(Spell("water"), boss));
        Assert.Equal(1f, FormWorld.WeaknessFactor(Spell("blood"), boss));
    }

    [Fact]
    public void AReturnedBoltOfFireGlancesOffWhatStandsFireAndAPlainMissileStrikesIt()
    {
        int LostToReturned(string item, string kind)
        {
            var mob = Lone(kind);
            var grip = new MissileGrip(_s.World);
            var missile = new ThrownProjectile(ContentRegistry.RequireItem(item).Id, mob.Position, Vector3.UnitX * 5f, 20f, 1f);
            grip.Return(missile, _mage.Context);
            grip.Update(0.02f);
            Assert.True(missile.IsExpired, $"the {item} passed through the {kind}");
            return mob.MaxHealth - mob.Health;
        }

        Assert.Equal(0, LostToReturned("ember_shard", "hellbrute"));
        Assert.True(LostToReturned("ember_shard", "goblin") > 0);
        Assert.True(LostToReturned("bone", "hellbrute") > 0);
    }
}
