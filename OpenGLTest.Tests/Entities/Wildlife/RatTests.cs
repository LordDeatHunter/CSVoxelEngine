using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.Status;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>The rats' rules: a rat harries (in, a bite, out, in again), a plague rat is the same rat doubled whose
/// bite leaves the plague, the plague is the slower, longer, deeper poison, and how a pack is made up.</summary>
public sealed class RatTests
{
    private const float Dt = 1f / 60f;

    public RatTests() => TestContent.EnsureLoaded();

    private static (WildlifeManager Manager, Rat Rat, StubTarget Player, ChunkManager Chunks) Hunt(WildlifeKind kind)
    {
        var chunks = MobTestWorld.WideFloor(ContentRegistry.RequireBlock("stone").Id);
        var manager = new WildlifeManager(WildlifeSpecies.Names.Select(EntityRegistry.Require), null);
        var name = WildlifeSpecies.NameOf(kind);
        var rat = Assert.IsType<Rat>(manager.Spawn(name,
            new Vector3(0.5f, 1f + WildlifeSpecies.HeightOf(name) * 0.5f, 0.5f), spawnIn: false));
        var player = new StubTarget(StubTarget.EyeAt(new Vector3(5.5f, 1f, 0.5f))) { Effects = new StatusEffectSet() };
        return (manager, rat, player, chunks);
    }

    [Fact]
    public void ARatRunsInBitesBacksOffAndComesAgain()
    {
        var (manager, rat, player, chunks) = Hunt(WildlifeKind.CaveRat);
        var drops = new DropManager();
        var targets = new List<IMobTarget> { player };
        float Gap() => MathF.Abs(rat.Position.X - player.Eye.X);

        var retreats = 0;
        var wasRetreating = false;
        var farthestWhileRetreating = 0f;
        for (var t = 0f; t < 8f; t += Dt)
        {
            manager.Update(Dt, chunks, drops, targets);
            if (rat.IsRetreating && !wasRetreating) retreats++;
            if (rat.IsRetreating) farthestWhileRetreating = MathF.Max(farthestWhileRetreating, Gap());
            wasRetreating = rat.IsRetreating;
        }

        Assert.True(retreats >= 2, $"it bit and backed off {retreats} times in eight seconds: it never came again");
        Assert.True(farthestWhileRetreating > WildlifeConfig.RatBiteReach, "it backed off no farther than its own reach");
        // Every bite is in the species' range
        Assert.InRange(player.DamageTaken, retreats > 0 ? WildlifeConfig.RatBiteDamageMin : 0,
            retreats * WildlifeConfig.RatBiteDamageMax);
        Assert.Equal(0u, player.Effects!.Mask);
    }

    [Fact]
    public void AnIdleRatFarFromEverybodyFadesOut()
    {
        var (manager, rat, _, chunks) = Hunt(WildlifeKind.CaveRat);
        // Straight overhead, in play but out of its reach: far by the way down alone
        var above = new StubTarget(new Vector3(0.5f, MobConfig.MobIdleDespawnMinDistanceBlocks + 20f, 0.5f)) { IsFlying = true };
        var drops = new DropManager();
        for (var t = 0f; t < MobConfig.MobIdleDespawnSeconds + 2f && !rat.IsDying; t += Dt)
            manager.Update(Dt, chunks, drops, [above]);
        Assert.True(rat.IsDying, "a rat with nothing to do far from everybody never left");
        Assert.Empty(drops.Drops);
    }

    [Fact]
    public void APlagueRatIsTheRatDoubledAndItsBiteLeavesThePlague()
    {
        var rat = EntityRegistry.Require(Rat.RatName);
        var plague = EntityRegistry.Require(Rat.PlagueName);
        Assert.Equal(rat.MaxHealth * WildlifeConfig.PlagueRatFactor, plague.MaxHealth);
        Assert.True(Rat.HeightOf(WildlifeKind.PlagueRat) > Rat.HeightOf(WildlifeKind.CaveRat));

        var (manager, biter, player, chunks) = Hunt(WildlifeKind.PlagueRat);
        for (var i = 0; i < 40; i++)
            Assert.InRange(biter.StrikeDamage, WildlifeConfig.RatBiteDamageMin * WildlifeConfig.PlagueRatFactor,
                WildlifeConfig.RatBiteDamageMax * WildlifeConfig.PlagueRatFactor);

        var drops = new DropManager();
        for (var t = 0f; t < 6f && player.DamageTaken == 0; t += Dt)
            manager.Update(Dt, chunks, drops, [player]);
        Assert.True(player.DamageTaken > 0, "the plague rat never bit");
        Assert.NotEqual(0, player.Effects!.Mask & (1 << StatusEffectRegistry.Require(Rat.PlagueEffect).Id));
    }

    [Fact]
    public void ThePlagueTakesLessATickMoreOftenForLongerAndMoreInAllThanPoison()
    {
        var plague = StatusEffectRegistry.Require(Rat.PlagueEffect);
        var poison = StatusEffectRegistry.Require(CorpseBloom.PoisonEffect);

        Assert.True(plague.DamageShare < poison.DamageShare);
        Assert.True(plague.TickSeconds < poison.TickSeconds);
        Assert.True(plague.DurationSeconds > poison.DurationSeconds);
        float Total(StatusEffect effect) => effect.DamageShare * (effect.DurationSeconds / effect.TickSeconds);
        Assert.True(Total(plague) > Total(poison));
    }

    [Fact]
    public void APlagueRatLeadsOnlyDeepPacksAndMayComeAlone()
    {
        // Above the depth line no roll makes a plague pack; from it down the low rolls do and the high ones do not
        for (var tier = 0; tier < WildlifeConfig.PlagueRatMinTier; tier++)
            Assert.False(RatPack.LedByPlague(tier, 0f));
        Assert.True(RatPack.LedByPlague(WildlifeConfig.PlagueRatMinTier, 0f));
        Assert.False(RatPack.LedByPlague(WildlifeConfig.PlagueRatMinTier + 3, 0.999f));

        for (var i = 0; i < 50; i++)
        {
            var roll = i / 50f;
            Assert.InRange(RatPack.SizeOf(plagueLed: false, roll, roll), WildlifeConfig.RatPackMin, WildlifeConfig.RatPackMax);
            Assert.InRange(RatPack.SizeOf(plagueLed: true, roll, 0.9f), WildlifeConfig.RatPackMin, WildlifeConfig.RatPackMax);
        }
        Assert.Equal(1, RatPack.SizeOf(plagueLed: true, 0.9f, 0f));
    }
}
