using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting.Self;

/// <summary>
/// What each heart does cast on yourself (sneak + right-click), on a server's flat world: the main effect lands on the
/// caster by its rule (a stone skin softens blows and slows, air throws the body up, water puts out the burning and
/// wets, blood trades health for mana, ...), it is paid and paced like an outward cast, it refreshes rather than
/// stacks, a charge makes it last longer, and nothing reaches a body no hit can reach.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SelfHeartRulesTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    private static StatusEffect Effect(string name) => StatusEffectRegistry.Require(name);

    // A survival mage with the heart `aspect` alone bound
    private (IDisposable Session, ServerPlayer Mage) MageWith(string circle)
    {
        var (client, mage) = _s.SurvivalMage("Mage");
        CastingServer.Bind(mage, circle);
        return (client, mage);
    }

    private void Cast(ServerPlayer mage, float charge = 0f) => Assert.Equal(CastVerdict.Cast, _s.CastSelf(mage, charge));

    // How much a mob's blow of `amount` takes off the mage, healed back after
    private static int BlowCost(ServerPlayer mage, int amount)
    {
        var before = mage.Status.Health;
        mage.Status.TakeDamage(amount, DamageSource.Mob);
        var cost = before - mage.Status.Health;
        mage.Status.Heal(cost);
        return cost;
    }

    [Fact]
    public void EarthTurnsTheSkinToStoneThatSoftensBlowsAndSlows()
    {
        var (session, mage) = MageWith("earth:_,_,_,_");
        using var _1 = session;
        var bare = BlowCost(mage, 10);
        Cast(mage);
        Assert.True(mage.Effects.IsActive(Effect(SelfEffects.StoneSkin)));
        Assert.True(BlowCost(mage, 10) < bare, "the stone skin did not soften a blow");
        Assert.True(mage.Effects.MoveFactor < 1f, "the stone skin did not slow its wearer");
        Assert.True(mage.Effects.Ward.KnockbackFactor < 1f);
    }

    [Fact]
    public void ASelfCastIsPaidPacedAndDiscoveredLikeAnOutwardCast()
    {
        var (session, mage) = MageWith("earth:_,_,_,_");
        using var _1 = session;
        var reading = mage.Inventory.Arcana;
        var mana = mage.Status.Mana.Current;
        Assert.Empty(reading.Spells);
        var pacing = new CastPacing();
        Assert.Equal(CastVerdict.Cast, _s.World.CastFor(mage.Context, 0, pacing, _s.World.Now, 0, onSelf: true));
        Assert.True(mage.Status.Mana.Current < mana, "the self cast cost no mana");
        Assert.Single(reading.Spells);
        // Straight after, the cast cooldown holds the next one back, self or not
        Assert.Equal(CastVerdict.Cooldown, _s.World.CastFor(mage.Context, 0, pacing, _s.World.Now, 0, onSelf: true));
        Assert.Equal(CastVerdict.Cooldown, _s.World.CastFor(mage.Context, 0, pacing, _s.World.Now, 0));
    }

    [Fact]
    public void ASelfCastRefreshesItsEffectAndAFullChargeLastsLonger()
    {
        var (session, mage) = MageWith("earth:_,_,_,_");
        using var _1 = session;
        var skin = Effect(SelfEffects.StoneSkin);
        Cast(mage);
        var tap = mage.Effects.RemainingSeconds(skin);
        _s.TickFor(1.0);
        Cast(mage);
        // Refreshed to the same length, not stacked on what was left
        Assert.Equal(tap, mage.Effects.RemainingSeconds(skin), 2);
        Cast(mage, charge: 1f);
        Assert.True(mage.Effects.RemainingSeconds(skin) > tap, "a full charge lasted no longer than a tap");
    }

    [Fact]
    public void NothingLandsOnABodyNoHitCanReach()
    {
        var (session, mage) = MageWith("earth:_,_,_,_");
        using var _1 = session;
        mage.Creative = true;
        Cast(mage);
        Assert.Equal(0u, mage.Effects.Mask);
    }

    [Fact]
    public void AirThrowsTheBodyUpAndSoftensTheLanding()
    {
        var (session, mage) = MageWith("air:_,_,_,_");
        using var _1 = session;
        mage.TakePendingKnockback(out _, out _);
        Cast(mage);
        Assert.True(mage.TakePendingKnockback(out _, out var lift) && lift > 0f, "air did not throw the mage up");
        Assert.True(mage.Effects.IsActive(Effect(SelfEffects.Featherfall)));
    }

    [Fact]
    public void WaterPutsOutTheBurningAndWetsTheBody()
    {
        var (session, mage) = MageWith("water:_,_,_,_");
        using var _1 = session;
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Burning);
        Cast(mage);
        Assert.False(mage.Effects.IsActive(Effect(SelfEffects.Burning)));
        Assert.True(mage.Effects.IsActive(Effect(SelfEffects.Soaked)));
    }

    [Fact]
    public void BloodTradesHealthForMana()
    {
        var (session, mage) = MageWith("blood:_,_,_,_");
        using var _1 = session;
        // Half the pool spent, so the cast must add to what is left rather than set the pool to its gain
        mage.Status.Mana.TrySpend(mage.Status.Mana.Current * 0.5f, creative: false);
        var (health, mana) = (mage.Status.Health, mage.Status.Mana.Current);
        Cast(mage);
        Assert.True(mage.Status.Health < health, "the blood cast cost no health");
        Assert.True(mage.Status.Mana.Current > mana, "the blood cast gave no mana back");
    }

    [Fact]
    public void GravityMakesTheBodyLight()
    {
        var (session, mage) = MageWith("gravity:_,_,_,_");
        using var _1 = session;
        Cast(mage);
        var ward = mage.Effects.Ward;
        Assert.True(ward.JumpFactor > 1f && ward.GravityFactor < 1f && mage.Effects.FallImmune);
        // The server lets the higher jump rise as far as it goes
        Assert.True(MovementStateOf(mage) > 1f);
    }

    private static float MovementStateOf(ServerPlayer mage)
    {
        var state = new MovementState();
        state.NoteJumpApexScale(mage.Effects.Ward.JumpFactor, mage.Effects.Ward.GravityFactor);
        return state.JumpApexScale;
    }

    [Fact]
    public void MetalGivesAShortArmorThatSoftensBlowsAndEnds()
    {
        var (session, mage) = MageWith("metal:_,_,_,_");
        using var _1 = session;
        var bare = BlowCost(mage, 10);
        Cast(mage);
        var iron = Effect(SelfEffects.IronSkin);
        Assert.True(BlowCost(mage, 10) < bare);
        _s.TickFor(mage.Effects.RemainingSeconds(iron) + 0.5);
        Assert.False(mage.Effects.IsActive(iron));
    }

    [Fact]
    public void StormShocksTheNextMobWhoseBlowLandsAndShocksAWetCaster()
    {
        var (session, mage) = MageWith("storm:_,_,_,_");
        using var _1 = session;
        Cast(mage);
        var charge = Effect(SelfEffects.StaticCharge);
        Assert.True(mage.Effects.IsActive(charge));
        var slime = _s.Spawn(mage, 2f, size: 4);
        var slimeHealth = slime.Health;
        _s.TickFor(0.2);
        mage.TakeHit(2, HitKind.Melee, Vector3.UnitX, 0f, 0f, "Slime");
        _s.TickUntil(() => slime.Health < slimeHealth, "the static did not shock the mob that struck", 5);
        Assert.False(mage.Effects.IsActive(charge));

        // Soaked, the crackle reaches its caster too
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Soaked);
        var health = mage.Status.Health;
        Cast(mage);
        Assert.True(mage.Status.Health < health, "a soaked caster was not shocked");
    }

    [Fact]
    public void LightMakesTheBodyGlow()
    {
        var (session, mage) = MageWith("light:_,_,_,_");
        using var _1 = session;
        Cast(mage);
        Assert.True(mage.Effects.IsActive(Effect(SelfEffects.Radiant)));
        Assert.NotEqual(Vector3.Zero, mage.Effects.LightLinear);
    }

    [Fact]
    public void FrostEndsTheBurningAndCools()
    {
        var (session, mage) = MageWith("frost:_,_,_,_");
        using var _1 = session;
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Burning);
        mage.Status.Exposure.Set(0.8f, 0f);
        Cast(mage);
        Assert.False(mage.Effects.IsActive(Effect(SelfEffects.Burning)));
        Assert.True(mage.Status.Exposure.Heat < 0.8f && mage.Status.Exposure.Cold > 0f);
    }

    [Fact]
    public void FireWarmsAndDriesAtAPrice()
    {
        var (session, mage) = MageWith("fire:_,_,_,_");
        using var _1 = session;
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Frostburn);
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Soaked);
        mage.Status.Exposure.Set(0f, 0.8f);
        var health = mage.Status.Health;
        Cast(mage);
        Assert.False(mage.Effects.IsActive(Effect(SelfEffects.Frostburn)));
        Assert.False(mage.Effects.IsActive(Effect(SelfEffects.Soaked)));
        Assert.True(mage.Status.Exposure.Cold < 0.8f);
        Assert.True(mage.Status.Health < health, "warming cost nothing");
        // A held heart on yourself is one cast: no channel is left running
        Assert.False(mage.Context.Channel.IsHeld);
    }

    [Fact]
    public void GrowthHealsAStillBodyFasterThanItWouldHeal()
    {
        var (session, mage) = MageWith("growth:_,_,_,_");
        using var _1 = session;
        var (session2, other) = _s.SurvivalMage("Other");
        using var _2 = session2;
        mage.Status.TakeDamage(10);
        other.Status.TakeDamage(10);
        Cast(mage);
        Assert.True(mage.Effects.IsActive(Effect(SelfEffects.Verdant)));
        _s.TickFor(6.0);
        Assert.True(mage.Status.Health > other.Status.Health, "the verdant body healed no faster than a bare one");
    }

    [Fact]
    public void SoulCallsASpiritThatStrikesWhatHitsItsCaster()
    {
        var (session, mage) = MageWith("soul:_,_,_,_");
        using var _1 = session;
        Cast(mage);
        Assert.Single(_s.BodiesOf(SpellBodyShape.Spirit));
        var slime = _s.Spawn(mage, 2.5f, size: 4);
        var slimeHealth = slime.Health;
        _s.TickFor(0.5);
        Assert.Equal(slimeHealth, slime.Health);
        mage.TakeHit(2, HitKind.Melee, Vector3.UnitX, 0f, 0f, "Slime");
        _s.TickUntil(() => slime.Health < slimeHealth, "the spirit did not answer the blow", 8);
        // A second call sends the first spirit home
        Cast(mage);
        _s.TickFor(0.1);
        Assert.Single(_s.BodiesOf(SpellBodyShape.Spirit));
    }

    [Fact]
    public void MirrorRaisesAPaneThatStandsWhereTheCasterLooks()
    {
        var (session, mage) = MageWith("mirror:_,_,_,_");
        using var _1 = session;
        mage.Aim(mage.Position, Vector3.UnitX);
        Cast(mage);
        _s.TickFor(0.1);
        var pane = Assert.Single(_s.BodiesOf(SpellBodyShape.Pane));
        Assert.True(pane.Position.X > mage.Position.X + 0.5f);
        mage.Aim(mage.Position, -Vector3.UnitX);
        _s.TickFor(0.1);
        Assert.True(pane.Position.X < mage.Position.X - 0.5f, "the pane did not turn with its caster");
    }

    [Fact]
    public void VoidDrawsTheDropsAroundToTheCaster()
    {
        var (session, mage) = MageWith("void:_,_,_,_");
        using var _1 = session;
        var at = _s.Ahead(mage, 7f) with { Y = _s.FloorY + 1.2f };
        _s.World.DropSpawner.SpawnAt(CastingServer.Stone, at, Vector3.Zero, pickupDelaySeconds: 0f);
        var drop = _s.World.Drops[^1];
        var before = Vector3.Distance(drop.Position, mage.Position);
        Cast(mage);
        _s.TickFor(1.0);
        Assert.True(!_s.World.Drops.Any(d => ReferenceEquals(d, drop)) || Vector3.Distance(drop.Position, mage.Position) < before - 2f,
            "the drop was not drawn in");
    }

    [Fact]
    public void TimeQuickensForABreath()
    {
        var (session, mage) = MageWith("time:_,_,_,_");
        using var _1 = session;
        Cast(mage);
        var quick = Effect(SelfEffects.Quickened);
        Assert.True(mage.Effects.Ward.SpeedFactor > 1f);
        _s.TickFor(mage.Effects.RemainingSeconds(quick) + 0.5);
        Assert.Equal(1f, mage.Effects.Ward.SpeedFactor);
    }

    [Fact]
    public void HungerFeedsFromWildPlantsAndBitesWithoutThem()
    {
        var (session, mage) = MageWith("hunger:_,_,_,_");
        using var _1 = session;
        var health = mage.Status.Health;
        Cast(mage);
        Assert.True(mage.Status.Health < health, "with no plant near, hunger did not bite");

        var fern = ContentRegistry.RequireBlock("fern").Id;
        var feet = mage.Position - Vector3.UnitY * Camera.EyeHeight;
        for (var dx = -2; dx <= 2; dx++)
            _s.SetCell((int)MathF.Floor(feet.X) + dx, _s.FloorY + 1, (int)MathF.Floor(feet.Z) + 2, fern);
        mage.Status.TakeDamage(8);
        health = mage.Status.Health;
        Cast(mage);
        Assert.True(mage.Status.Health > health, "the plants around fed nothing");
        // Grazed, never eaten away
        Assert.Equal(fern, _s.World.GetChunkManager().GetBlockGlobal((int)MathF.Floor(feet.X), _s.FloorY + 1,
            (int)MathF.Floor(feet.Z) + 2));
    }

    [Fact]
    public void EchoPingsForItsCasterAlone()
    {
        var (session, mage) = MageWith("echo:_,_,_,_");
        using var _1 = session;
        _s.World.SpellFx.ClearPending();
        Cast(mage);
        var ping = Assert.Single(_s.World.SpellFx.Pending, fx => fx.Kind == SpellFxKind.Ping);
        Assert.Equal(mage.Context.PlayerId, ping.CasterId);
        Assert.True(ping.Size > 0f);
    }

    [Fact]
    public void EveryHeartHasASelfEffectAndWrapsItsCasterInItsOwnStrip()
    {
        foreach (var aspect in ArcanaRegistry.Catalog.Base)
            Assert.True(SelfHearts.Of(aspect.Heart.Form) != null, $"the {aspect.Name} heart does nothing on yourself");

        var (session, mage) = MageWith("storm:_,_,_,_");
        using var _1 = session;
        _s.World.SpellFx.ClearPending();
        Cast(mage);
        var wrap = Assert.Single(_s.World.SpellFx.Pending, fx => fx.Kind == SpellFxKind.Wrap);
        Assert.Equal(mage.Context.PlayerId, wrap.CasterId);
        Assert.Equal(SpellLook.SpriteOf(CastingServer.Bind(mage, "storm:_,_,_,_")), wrap.Sprite);
        // Nothing flies outward
        Assert.DoesNotContain(_s.World.SpellFx.Pending, fx => fx.Kind is SpellFxKind.Bolt or SpellFxKind.Beam);
    }
}
