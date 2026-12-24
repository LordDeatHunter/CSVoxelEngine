using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Traits;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting;

/// <summary>
/// What each of the ten traits adds to a spell, on a server's flat world, carried by the ice spikes (a form that has
/// none of them by itself): root and encase hold a mob but never a miniboss and never twice in a row; chain jumps to
/// a mob off the spell's path; leech feeds the caster; stick marks a mob and bleeds it; linger and cloud leave one
/// place that hurts what comes into it and goes away; split throws a fixed number of splinters that do not split;
/// wither wilts wild plants and leaves a player's; skyfall strikes only under an open sky. And whatever trait rides
/// on whatever form, the cast runs, stays under its caster's cap and leaves nothing behind.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TraitRulesTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    private static ushort Bit(string effect) => StatusEffectRegistry.Require(effect).Bit;

    // A creative mage with `circle` bound, whose reading carries `trait`
    private (IDisposable Session, ServerPlayer Mage, int Strength) MageWith(string circle, string trait)
    {
        var (client, mage) = _s.Mage("Mage");
        mage.Creative = true;
        var reading = CastingServer.Bind(mage, circle);
        var strength = reading.StrengthOf(trait);
        Assert.True(strength > 0, $"'{circle}' no longer carries {trait}");
        return (client, mage, strength);
    }

    private void CastAt(ServerPlayer mage, Mob mob) => Assert.Equal(CastVerdict.Cast, _s.Cast(mage, mob.SightOrigin));

    [Fact]
    public void RootHoldsAMobThenLetsItRestAndNeverHoldsAMiniboss()
    {
        var (session, mage, _) = MageWith("frost:growth,_,_,_", "root");
        using var _1 = session;
        var slime = _s.Spawn(mage, 4f, size: 4);
        CastAt(mage, slime);
        _s.TickUntil(() => (slime.Effects.Mask & Bit(RootTrait.Effect)) != 0, "the root never held the slime", 10);
        Assert.NotEmpty(_s.BodiesOf(SpellBodyShape.Vine));

        // Held just now, it cannot be held again at once, by any spell
        Assert.False(HoldResistance.TryHold(slime, 2f, out var _));
        // A fresh mob is held for a share of the time its size leaves, and a miniboss for none
        var fresh = _s.Spawn(mage, -6f);
        Assert.True(HoldResistance.TryHold(fresh, 2f, out var held));
        Assert.Equal(2f * HoldResistance.Share(fresh), held);
        var boar = _s.Spawn(mage, -9f, entity: "dire_boar");
        Assert.True(boar.Type.IsMiniboss);
        Assert.Equal(0f, HoldResistance.Share(boar));
        Assert.False(HoldResistance.TryHold(boar, 2f, out var _));
    }

    [Fact]
    public void EncaseFreezesAMobInIceThatIsOnlyDrawnAndThaws()
    {
        var (session, mage, _) = MageWith("frost:frost+,_,_,_", "encase");
        using var _1 = session;
        var slime = _s.Spawn(mage, 4f, size: 4);
        var chunks = _s.World.GetChunkManager();
        var (x, z) = ((int)MathF.Floor(slime.Position.X), (int)MathF.Floor(slime.Position.Z));

        CastAt(mage, slime);
        _s.TickUntil(() => (slime.Effects.Mask & Bit(EncaseTrait.Effect)) != 0, "the slime was never encased", 10);
        Assert.Single(_s.BodiesOf(SpellBodyShape.Ice));
        // No cell was written: the ice is a body
        for (var dx = -1; dx <= 1; dx++)
        for (var up = 1; up <= 3; up++)
            Assert.Equal(BlockType.Air, chunks.GetBlockGlobal(x + dx, _s.FloorY + up, z));
        Assert.True(slime.Effects.MoveFactor < 0.1f && slime.Effects.AttackFactor < 0.1f);

        _s.TickFor(8);
        Assert.Equal(0, slime.Effects.Mask & Bit(EncaseTrait.Effect));
        Assert.Empty(_s.BodiesOf(SpellBodyShape.Ice));
    }

    [Fact]
    public void ChainJumpsFromTheMobHitToOneOffTheSpellsPath()
    {
        var (session, mage, _) = MageWith("frost:storm,_,_,_", "chain");
        using var _1 = session;
        var hit = _s.Spawn(mage, 4f, size: 4);
        var aside = _s.Spawn(mage, 4f, aside: 3f, size: 4);
        var far = _s.Spawn(mage, 4f, aside: -3f - TraitEffectConfig.ChainTraitReachBlocks * 2f, size: 4);
        var (asideHealth, farHealth) = (aside.Health, far.Health);

        CastAt(mage, hit);
        _s.TickFor(1.0);
        Assert.True(aside.Health < asideHealth, "the spell did not jump to the mob beside its path");
        Assert.Equal(farHealth, far.Health);
    }

    [Fact]
    public void LeechFeedsItsCasterFromTheDamageDealt()
    {
        var (session, mage, _) = MageWith("frost:blood,_,_,_", "leech");
        using var _1 = session;
        mage.Status.TakeDamage(8);
        var hurt = mage.Health;

        // A cast that hits nothing feeds nothing
        _s.Cast(mage, _s.Ahead(mage, 6f));
        _s.TickFor(1.5);
        Assert.Equal(hurt, mage.Health);

        for (var i = 0; i < 6 && mage.Health == hurt; i++)
        {
            CastAt(mage, _s.Spawn(mage, 4f, size: 4));
            _s.TickFor(1.2);
        }
        Assert.True(mage.Health > hurt, "a leeching spell that hit fed its caster nothing");
    }

    [Fact]
    public void StickMarksAMobBleedsItAndLetsGo()
    {
        var (session, mage, _) = MageWith("frost:metal,_,_,_", "stick");
        using var _1 = session;
        var slime = _s.Spawn(mage, 4f, size: 5);
        Assert.False(StuckMetal.Has(slime));

        CastAt(mage, slime);
        _s.TickUntil(() => StuckMetal.Has(slime), "nothing stuck in the slime", 10);
        Assert.Single(_s.BodiesOf(SpellBodyShape.Stuck));
        _s.TickFor(0.6);
        var health = slime.Health;
        _s.TickFor(TraitEffectConfig.StickBleedSeconds * 1.5);
        Assert.True(slime.IsDead || slime.Health < health, "a mob with shards in it does not bleed");

        _s.TickFor(30);
        Assert.False(StuckMetal.Has(slime));
        Assert.Empty(_s.BodiesOf(SpellBodyShape.Stuck));
    }

    [Theory]
    [InlineData("frost:fire+,_,_,_", "linger", SpellBodyShape.Patch)]
    [InlineData("frost:water+,_,_,_", "cloud", SpellBodyShape.Cloud)]
    public void ALandingLeavesOnePlaceThatHurtsWhatComesIntoItAndGoesAway(string circle, string trait, SpellBodyShape shape)
    {
        var (session, mage, _) = MageWith(circle, trait);
        using var _1 = session;
        var slime = _s.Spawn(mage, 4f, size: 4);

        CastAt(mage, slime);
        _s.TickUntil(() => _s.BodiesOf(shape).Count > 0, $"the spell left no {shape}", 10);
        // One cast leaves one, however many spikes land and however long it stands
        var place = Assert.Single(_s.BodiesOf(shape));
        _s.ClearMobs();
        _s.Tick();
        var late = _s.Spawn(mage, place.Position.X - mage.Position.X, size: 4);
        var health = late.Health;
        _s.TickFor(TraitEffectConfig.ZoneTickSeconds * 3);
        Assert.True(late.Health < health, $"a mob that came into the {shape} was not hurt");
        Assert.True(_s.BodiesOf(shape).Count <= 1, $"the {shape} left another");

        _s.TickFor(20);
        Assert.Empty(_s.BodiesOf(shape));
    }

    [Fact]
    public void SplitThrowsItsSplintersOnceAndTheyDoNotSplit()
    {
        var (session, mage, strength) = MageWith("frost:earth+,_,_,_", "split");
        using var _1 = session;
        var slime = _s.Spawn(mage, 4f, size: 6);

        CastAt(mage, slime);
        var most = 0;
        for (var i = 0; i < 60; i++)
        {
            _s.Tick();
            most = Math.Max(most, _s.Bodies.OfType<SplinterBody>().Count());
        }
        Assert.Equal(strength + 1, most);
    }

    [Fact]
    public void WitherSickensAMobAndWiltsWildPlantsButNeverAPlayers()
    {
        var (session, mage, _) = MageWith("frost:blood+,_,_,_", "wither");
        using var _1 = session;
        var plant = BlockType.ById.First(b => b is { SwaysFromRoot: true, Flammable: true })!.Id;
        var eye = mage.Position;
        var chunks = _s.World.GetChunkManager();
        var (x0, z0) = ((int)MathF.Floor(eye.X), (int)MathF.Floor(eye.Z));
        var wild = new List<(int X, int Z)>();
        var planted = new List<(int X, int Z)>();
        for (var ahead = 1; ahead <= 3; ahead++)
        {
            wild.Add((x0 + ahead, z0 + 1));
            planted.Add((x0 + ahead, z0 - 1));
        }
        foreach (var (x, z) in wild.Concat(planted)) _s.SetCell(x, _s.FloorY + 1, z, plant);
        foreach (var (x, z) in planted) chunks.MarkPlayerPlaced(x, _s.FloorY + 1, z);
        var slime = _s.Spawn(mage, 5f, size: 5);

        CastAt(mage, slime);
        _s.TickUntil(() => (slime.Effects.Mask & Bit(WitherTrait.Effect)) != 0 || slime.IsDead, "the slime never withered", 10);
        _s.TickFor(1.0);

        Assert.Contains(wild, c => chunks.GetBlockGlobal(c.X, _s.FloorY + 1, c.Z) != plant);
        Assert.All(planted, c => Assert.Equal(plant, chunks.GetBlockGlobal(c.X, _s.FloorY + 1, c.Z)));
        // A wither is no fire: nothing it wilted may carry a blaze to the player's own plants
        Assert.Equal(0, _s.World.Fires.Count);
    }

    [Fact]
    public void SkyfallStrikesUnderAnOpenSkyAndNotUnderARoof()
    {
        var (session, mage, _) = MageWith("frost:storm+,_,_,_", "skyfall");
        using var _1 = session;
        var slime = _s.Spawn(mage, 4f, size: 6);

        bool StrikeWithin(double seconds)
        {
            for (var t = 0.0; t < seconds; t += 0.02)
            {
                _s.Tick();
                if (_s.Bodies.OfType<SkyStrikeBody>().Any()) return true;
            }
            return false;
        }

        CastAt(mage, slime);
        Assert.True(StrikeWithin(2.0), "no bolt came from an open sky");
        _s.TickFor(3);

        // A roof over the whole lane
        var eye = mage.Position;
        for (var ahead = -1; ahead <= 14; ahead++)
        for (var aside = -3; aside <= 3; aside++)
            _s.SetCell((int)MathF.Floor(eye.X) + ahead, _s.FloorY + 6, (int)MathF.Floor(eye.Z) + aside, CastingServer.Stone);
        Assert.False(SkyfallTrait.SkyIsOpen(_s.World.Circles.Forms!, slime.Position));
        var health = slime.IsDead ? 0 : slime.Health;
        if (slime.IsDead) slime = _s.Spawn(mage, 4f, size: 6);
        CastAt(mage, slime);
        Assert.False(StrikeWithin(2.0), "a bolt struck through a roof");
        // The spell itself still landed
        Assert.True(slime.IsDead || health == 0 || slime.Health < health);
    }

    [Fact]
    public void EveryTraitRidesOnEveryFormUnderTheCasterCapAndLeavesNothingBehind()
    {
        var (client, mage) = _s.Mage("Mage");
        using var _1 = client;
        mage.Creative = true;
        // Every form, with ring orbs that between them carry every trait there is
        string[] hearts = ["frost", "water", "air", "growth", "storm", "blood", "metal", "fire", "earth", "light",
            "void", "time", "gravity", "mirror", "hunger", "echo", "soul"];
        string[] rings = ["growth", "storm", "blood", "metal", "fire+", "water+", "earth+", "blood+", "frost+", "storm+",
            "void", "time", "gravity", "mirror", "hunger", "echo", "soul", "light+"];
        string[] traits = ["root", "chain", "leech", "stick", "linger", "cloud", "split", "wither", "encase", "skyfall",
            "pull", "lift", "bounce", "repeat", "devour", "phase", "seek", "glow", "blind"];
        var carried = new HashSet<string>();
        Mob? slime = null;
        // Two orbs a circle, so the traits also meet each other
        foreach (var heart in hearts)
        for (var pair = 0; pair < rings.Length / 2; pair++)
        {
            var ring = $"{rings[pair]},{rings[pair + rings.Length / 2]}";
            var reading = CastingServer.Bind(mage, $"{heart}:{ring},_,_");
            foreach (var trait in traits)
                if (reading.StrengthOf(trait) > 0)
                    carried.Add(trait);
            if (slime == null || slime.IsDead || slime.IsDying || MathF.Abs(slime.Position.X - mage.Position.X - 4f) > 3f)
            {
                _s.ClearMobs();
                _s.Tick();
                slime = _s.Spawn(mage, 4f, size: 6);
            }
            // A held form is held for a few ticks, a thrown one cast again at once
            for (var i = 0; i < 4; i++)
            {
                Assert.Equal(CastVerdict.Cast, _s.Cast(mage, slime.SightOrigin));
                _s.Tick(SpellConfig.ChannelTickSeconds);
                var live = _s.Bodies.Count(b => !b.Expired);
                Assert.True(live <= FormFlightConfig.MaxBodiesPerCaster, $"{heart}:{ring} has {live} bodies alive");
            }
        }
        Assert.Equal(traits.Order(), carried.Order());

        mage.Context.Channel.Stop();
        _s.ClearMobs();
        // A spirit lives longest, and where it ends its glow still hangs a while; nothing may keep itself going past that
        var waited = 0f;
        for (; _s.Bodies.Count > 0 && waited < 60f; waited += 1f) _s.TickFor(1f);
        Assert.True(_s.Bodies.Count == 0, $"still alive after {waited} s: {string.Join(", ", _s.Bodies.Select(b => b.GetType().Name))}");
    }
}
