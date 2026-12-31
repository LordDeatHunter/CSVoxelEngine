using System;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting.Self;

/// <summary>What each heart does cast on yourself (sneak + right-click), on a server's flat world.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SelfHeartRulesTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    // A survival mage with the heart `aspect` alone bound
    private (IDisposable Session, ServerPlayer Mage) MageWith(string circle)
    {
        var (client, mage) = _s.SurvivalMage("Mage");
        CastingServer.Bind(mage, circle);
        return (client, mage);
    }

    private void Cast(ServerPlayer mage, float charge = 0f) => Assert.Equal(CastVerdict.Cast, _s.CastSelf(mage, charge));

    [Fact]
    public void ASelfCastIsPaidPacedAndDiscoveredLikeAnOutwardCast()
    {
        var (session, mage) = MageWith("earth:_,_,_,_");
        using var _1 = session;
        var reading = mage.Inventory.Arcana;
        var mana = mage.Status.Mana.Current;
        Assert.Empty(reading.Spells);
        var pacing = new CastPacing();
        Assert.Equal(CastVerdict.Cast, _s.World.Caster.CastFor(mage.Context, 0, pacing, _s.World.Clock.Now, 0, onSelf: true));
        Assert.True(mage.Status.Mana.Current < mana, "the self cast cost no mana");
        Assert.Single(reading.Spells);
        // Straight after, the cast cooldown holds the next one back, self or not
        Assert.Equal(CastVerdict.Cooldown, _s.World.Caster.CastFor(mage.Context, 0, pacing, _s.World.Clock.Now, 0, onSelf: true));
        Assert.Equal(CastVerdict.Cooldown, _s.World.Caster.CastFor(mage.Context, 0, pacing, _s.World.Clock.Now, 0));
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
