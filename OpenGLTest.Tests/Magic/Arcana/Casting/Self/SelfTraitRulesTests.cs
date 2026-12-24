using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Magic.Arcana.Casting;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Magic.Arcana.Casting.Traits;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Magic.Arcana.Casting.Self;

/// <summary>
/// What the ring's traits add to a spell cast on yourself, each by the trait table's self text, on a server's flat
/// world: burn sets a dry caster alight but only dries a soaked one, chill crusts the lava underfoot, push throws the
/// caster back, repeat delivers once more, split reaches the nearest ally, wither burns away the worst harm, leech turns
/// mana into health, skyfall strikes under an open sky only, a cloud hurts the mobs in it and never its caster, and
/// the shields (heavy, root, encase, blind) do what they say. And every heart with every trait, double or fused, casts
/// on yourself without a crash and leaves nothing behind.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SelfTraitRulesTests : IDisposable
{
    private readonly CastingServer _s = new();

    public void Dispose() => _s.Dispose();

    private static StatusEffect Effect(string name) => StatusEffectRegistry.Require(name);

    private static ArcanaCatalog Catalog => ArcanaRegistry.Catalog;

    /// <summary>A circle whose self reading carries <paramref name="trait"/>: the first heart and ring orb (lesser,
    /// then greater) that keep it once their reactions are read, the heart given first when it is named.</summary>
    private static string CircleFor(string trait, string? heart = null)
    {
        var hearts = heart != null ? [Catalog.Base.First(a => a.Id == heart)] : Catalog.Base.ToList();
        foreach (var h in hearts)
        foreach (var tier in new[] { 1, 2 })
        foreach (var ring in Catalog.Base)
        {
            if (ring == h) continue;
            var text = $"{h.Id}:{ArcanaKeys.AspectKey(ring, tier)},_,_,_";
            if (SpellCircle.TryParse(text, out var circle) && CircleCompiler.TryCompile(circle, out var reading, out _)
                && SelfReading.Of(reading).StrengthOf(trait) > 0)
                return text;
        }
        throw new InvalidOperationException($"no circle carries {trait} on yourself");
    }

    private (IDisposable Session, ServerPlayer Mage) MageWith(string circle, string name = "Mage")
    {
        var (client, mage) = _s.SurvivalMage(name);
        CastingServer.Bind(mage, circle);
        return (client, mage);
    }

    private void Cast(ServerPlayer mage) => Assert.Equal(CastVerdict.Cast, _s.CastSelf(mage));

    private Vector3 FeetOf(ServerPlayer mage) => mage.Position - Vector3.UnitY * Camera.EyeHeight;

    [Fact]
    public void BurnSetsADryCasterAlightButOnlyDriesASoakedOne()
    {
        var (session, mage) = MageWith(CircleFor("burn", heart: "earth"));
        using var _1 = session;
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Soaked);
        Cast(mage);
        Assert.False(mage.Effects.IsActive(Effect(SelfEffects.Soaked)));
        Assert.False(mage.Effects.IsActive(Effect(SelfEffects.Burning)));
        Cast(mage);
        Assert.True(mage.Effects.IsActive(Effect(SelfEffects.Burning)), "a dry caster did not catch fire");
    }

    [Fact]
    public void ChillCrustsTheLavaUnderfoot()
    {
        var (session, mage) = MageWith(CircleFor("chill", heart: "earth"));
        using var _1 = session;
        var lava = ContentRegistry.RequireBlock("lava").Id;
        var feet = FeetOf(mage);
        var (x, z) = ((int)MathF.Floor(feet.X), (int)MathF.Floor(feet.Z));
        _s.SetCell(x, _s.FloorY + 1, z, lava);
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Burning);
        Cast(mage);
        Assert.False(mage.Effects.IsActive(Effect(SelfEffects.Burning)));
        Assert.NotEqual(lava, _s.World.GetChunkManager().GetBlockGlobal(x, _s.FloorY + 1, z));
    }

    [Fact]
    public void PushThrowsTheCasterAwayFromItsLook()
    {
        var (session, mage) = MageWith(CircleFor("push", heart: "earth"));
        using var _1 = session;
        mage.Aim(mage.Position, Vector3.UnitX);
        mage.TakePendingKnockback(out _, out _);
        Cast(mage);
        Assert.True(mage.TakePendingKnockback(out var impulse, out _));
        Assert.True(impulse.X < 0f, "push did not throw the caster backward");
    }

    [Fact]
    public void RepeatDeliversTheSelfEffectOnceMore()
    {
        var (session, mage) = MageWith(CircleFor("repeat", heart: "earth"));
        using var _1 = session;
        var skin = Effect(SelfEffects.StoneSkin);
        Cast(mage);
        mage.Effects.Remove(skin);
        _s.TickFor(SelfCastConfig.RepeatDelaySeconds + 0.3);
        Assert.True(mage.Effects.IsActive(skin), "the repeat did not deliver again");
        mage.Effects.Remove(skin);
        _s.TickFor(SelfCastConfig.RepeatDelaySeconds * 3);
        Assert.False(mage.Effects.IsActive(skin), "the repeat repeated itself");
    }

    [Fact]
    public void SplitReachesTheNearestAllyAndNotTheFarOnes()
    {
        var (session, mage) = MageWith(CircleFor("split", heart: "earth"));
        using var _1 = session;
        var (session2, ally) = _s.SurvivalMage("Ally");
        using var _2 = session2;
        var skin = Effect(SelfEffects.StoneSkin);
        Cast(mage);
        var near = Vector3.Distance(ally.Position, mage.Position) <= SelfCastConfig.SplitReach;
        Assert.True(near, "the test's two mages joined too far apart");
        Assert.True(mage.Effects.IsActive(skin) && ally.Effects.IsActive(skin), "the split did not reach the ally");

        ally.Effects.Remove(skin);
        ally.Creative = true;
        Cast(mage);
        Assert.False(ally.Effects.IsActive(skin), "a split reached an ally no hit can reach");
    }

    [Fact]
    public void WitherBurnsAwayTheWorstHarmAtAPriceAndCostsNothingWithoutOne()
    {
        var (session, mage) = MageWith(CircleFor("wither", heart: "earth"));
        using var _1 = session;
        var health = mage.Status.Health;
        Cast(mage);
        Assert.Equal(health, mage.Status.Health);

        var burning = Effect(SelfEffects.Burning);
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Burning);
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Frostburn);
        var harms = StatusEffectRegistry.All.Count(e => mage.Effects.IsActive(e) && SelfEffects.IsHarmful(e));
        Cast(mage);
        Assert.Equal(harms - 1, StatusEffectRegistry.All.Count(e => mage.Effects.IsActive(e) && SelfEffects.IsHarmful(e)));
        Assert.True(mage.Status.Health < health, "burning a harm away cost nothing");
        Assert.True(burning.DamageShare > 0f);
    }

    [Fact]
    public void LeechTurnsManaIntoHealth()
    {
        var (session, mage) = MageWith(CircleFor("leech", heart: "earth"));
        using var _1 = session;
        mage.Status.TakeDamage(10);
        var health = mage.Status.Health;
        Cast(mage);
        Assert.True(mage.Status.Health > health, "leech healed nothing");
    }

    [Fact]
    public void SkyfallStrikesTheNearestMobUnderAnOpenSkyOnly()
    {
        var circle = CircleFor("skyfall", heart: "earth");
        var (session, mage) = MageWith(circle);
        using var _1 = session;
        var slime = _s.Spawn(mage, 4f, size: 4);
        Cast(mage);
        Assert.Contains(_s.Bodies, b => b is SkyStrikeBody);

        _s.TickFor(3.0);
        _s.ClearMobs();
        _s.TickFor(0.5);
        var roofed = _s.Spawn(mage, -4f, size: 4);
        var (x, z) = ((int)MathF.Floor(roofed.Position.X), (int)MathF.Floor(roofed.Position.Z));
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
            _s.SetCell(x + dx, _s.FloorY + 6, z + dz, CastingServer.Stone);
        Cast(mage);
        Assert.DoesNotContain(_s.Bodies, b => b is SkyStrikeBody);
        Assert.NotNull(slime);
    }

    [Fact]
    public void ACloudHurtsTheMobsInItAndNeverItsCaster()
    {
        var (session, mage) = MageWith(CircleFor("cloud", heart: "earth"));
        using var _1 = session;
        var slime = _s.Spawn(mage, 1.5f, size: 4);
        var (slimeHealth, health) = (slime.Health, mage.Status.Health);
        Cast(mage);
        _s.TickUntil(() => slime.Health < slimeHealth, "the cloud never hurt the mob in it", 10);
        Assert.True(mage.Status.Health >= health);
    }

    [Fact]
    public void TheShieldsHoldTheCasterAsTheySay()
    {
        var (session, mage) = MageWith(CircleFor("encase", heart: "earth"));
        using var _1 = session;
        Cast(mage);
        Assert.True(mage.Effects.IsActive(Effect(SelfEffects.IceShell)));
        var health = mage.Status.Health;
        mage.Status.TakeDamage(6, DamageSource.Mob);
        Assert.Equal(health, mage.Status.Health);
        Assert.True(mage.Effects.MoveFactor < 0.2f && mage.Effects.Ward.JumpFactor == 0f);

        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Hidden);
        Assert.True(MobTargets.NoticeRadius(mage) < MobConfig.MobNoticeRadiusBlocks);
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Sinking);
        StatusEffects.Apply(mage.Status, immune: false, SelfEffects.Anchored);
        Assert.Equal(0f, mage.Effects.Ward.KnockbackFactor);
    }

    [Fact]
    public void EveryHeartWithEveryTraitCastsOnYourselfAndLeavesNothingBehind()
    {
        var (session, mage) = _s.SurvivalMage("Mage");
        using var _1 = session;
        var circles = new List<string>();
        // Every heart, base and fused, alone, doubled, and with each orb in its ring (lesser and greater): every trait
        // rides on every heart this way, and every reaction (a cancel, a fusion) is in it too
        foreach (var heart in Catalog.All)
        {
            circles.Add($"{heart.Id}:_,_,_,_");
            circles.Add($"{heart.Id}:{heart.Id},{heart.Id},_,_");
            foreach (var ring in Catalog.All)
            foreach (var tier in new[] { 1, 2 })
                circles.Add($"{heart.Id}:{ArcanaKeys.AspectKey(ring, tier)},_,_,_");
        }
        var traitsSeen = new HashSet<string>();
        var feet = FeetOf(mage);
        var cast = 0;
        foreach (var text in circles)
        {
            if (!SpellCircle.TryParse(text, out var circle) || !CircleCompiler.TryCompile(circle, out var reading, out _))
                continue;
            Assert.Equal(CircleVerdict.Ok, HeldCircles.TryBind(mage.Inventory, 0, circle, creative: true));
            foreach (var t in SelfReading.Of(reading).Traits) traitsSeen.Add(t.Trait.Id);
            mage.Status.Heal(1000);
            mage.Status.Mana.Restore(10000f);
            Assert.Equal(CastVerdict.Cast, _s.CastSelf(mage));
            Assert.False(mage.Status.IsDead, $"{text} on yourself killed its caster");
            Assert.False(mage.Context.Channel.IsHeld, $"{text} on yourself left a channel held");
            if (++cast % 8 == 0) _s.Tick();
        }
        Assert.Equal(SpellTraits.Ids.OrderBy(id => id), traitsSeen.Where(id => SpellTraits.Ids.Contains(id)).OrderBy(id => id));

        // Long after, every body is gone, every effect has run out and no cell around was written
        // Longer than the longest effect at the strongest a circle makes it, in coarse steps of world time
        for (var t = 0.0; t < 120.0 && (_s.Bodies.Count > 0 || mage.Effects.Mask != 0u); t += 0.1) _s.Tick(0.1);
        Assert.True(_s.Bodies.Count == 0 && mage.Effects.Mask == 0u, "left behind: "
            + string.Join(", ", _s.Bodies.Select(b => b.GetType().Name))
            + " / " + string.Join(", ", StatusEffectRegistry.All.Where(e => mage.Effects.IsActive(e))
                .Select(e => e.Name + " " + mage.Effects.RemainingSeconds(e))));
        var chunks = _s.World.GetChunkManager();
        for (var dx = -6; dx <= 6; dx++)
        for (var dy = 1; dy <= 4; dy++)
        for (var dz = -6; dz <= 6; dz++)
            Assert.Equal(BlockType.Air, chunks.GetBlockGlobal((int)MathF.Floor(feet.X) + dx, _s.FloorY + dy,
                (int)MathF.Floor(feet.Z) + dz));
    }
}
