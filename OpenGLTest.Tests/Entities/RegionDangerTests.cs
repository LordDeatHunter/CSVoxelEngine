using System;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Networking;
using VoxelEngine.Status;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities;

/// <summary>
/// The regional danger ladder (PR-12): the tier is a pure function of where a mob spawns, never
/// falls with distance from the origin or with depth, is the highest of its parts, and only tiers 2 and up roll elites;
/// a tier scales a mob's pool and blows, an armored elite turns part of a blow aside and a swift one moves faster, and
/// the tier and trait survive the wire.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RegionDangerTests
{
    public RegionDangerTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    [Fact]
    public void TheTierNeverFallsWithDistanceOrDepthAndIsTheHighestOfItsParts()
    {
        var previous = 0;
        for (var d = 0f; d < MobConfig.RegionFarRadiusBlocks * 1.5f; d += 50f)
        {
            var tier = RegionDanger.DistanceTier(new Vector3(d, 20f, 0f));
            Assert.True(tier >= previous);
            previous = tier;
        }
        Assert.Equal(0, RegionDanger.DistanceTier(Vector3.Zero));
        Assert.Equal(RegionDanger.MaxTier, previous);

        previous = 0;
        for (var y = 40f; y > WorldGenerationConfig.BarrierTopY - 10f; y -= 8f)
        {
            var tier = RegionDanger.DepthTier(y);
            Assert.True(tier >= previous, $"depth {y}");
            previous = tier;
        }
        Assert.Equal(RegionDanger.MaxTier, previous);

        foreach (var at in new[] { new Vector3(100f, 20f, 50f), new Vector3(2000f, -200f, -900f), new Vector3(-3000f, 10f, 40f) })
        {
            var tier = RegionDanger.TierAt(at);
            Assert.Equal(tier, RegionDanger.TierAt(at));
            Assert.True(tier >= RegionDanger.DistanceTier(at) && tier >= RegionDanger.DepthTier(at.Y)
                        && tier >= RegionDanger.BiomeTier(at));
        }
    }

    [Fact]
    public void TheBiomeTiersFollowTheProgressionLadder()
    {
        int Tier(Biome biome) => RegionDanger.BiomeTier(biome);
        // spawn and forest, then the desert and the taiga (before and beside the tower), the jungle, the frozen wastes and the hot lands
        Assert.Equal(0, Tier(Biome.Forest));
        Assert.True(Tier(Biome.Desert) > Tier(Biome.Forest));
        Assert.True(Tier(Biome.Jungle) > Tier(Biome.Desert));
        Assert.True(Tier(Biome.Frozen) > Tier(Biome.Taiga));
        Assert.True(Tier(Biome.Taiga) > Tier(Biome.Forest));
        Assert.True(Tier(Biome.Taiga) < Tier(Biome.Jungle));
        Assert.True(Tier(Biome.Charred) >= Tier(Biome.Frozen));
        Assert.All(Enum.GetValues<Biome>(), biome => Assert.InRange(Tier(biome), 0, RegionDanger.MaxTier));
    }

    [Fact]
    public void ANativeKindIsRaisedOnlyPastItsHomeTier()
    {
        foreach (var at in new[] { new Vector3(100f, 20f, 50f), new Vector3(2000f, -200f, -900f), new Vector3(-3000f, 10f, 40f) })
        {
            var tier = RegionDanger.TierAt(at);
            Assert.Equal(tier, RegionDanger.TierFor(at, 0));
            for (var home = 0; home <= RegionDanger.MaxTier; home++)
                Assert.Equal(Math.Max(0, tier - home), RegionDanger.TierFor(at, home));
        }
        // The jungle's own kinds are made for the jungle: their home biome alone never raises them
        foreach (var native in new[] { "jungle_stalker", "centipede", "venom_spitter", "corpse_bloom" })
            Assert.Equal(RegionDanger.BiomeTier(Biome.Jungle), EntityRegistry.Require(native).HomeTier);
    }

    [Fact]
    public void ChampionsGrowMoreLikelyWithTheTierAndOnlyAChampionHasATrait()
    {
        for (var tier = 0; tier < RegionDanger.MaxTier; tier++)
            Assert.True(RegionDanger.ChampionChance(tier + 1) > RegionDanger.ChampionChance(tier));
        Assert.True(RegionDanger.ChampionChance(0) > 0f);

        // A roll past the chance is an ordinary mob whatever the trait rolls say
        Assert.Equal((false, ChampionTrait.None), RegionDanger.RollChampion(0.1f, 0.5f, 0f, 0.5f));
        // Inside it: a trait when its own roll allows, a bare champion otherwise, and every trait is reachable
        Assert.Equal((true, ChampionTrait.None), RegionDanger.RollChampion(0.1f, 0f, 0.99f, 0.5f));
        var traits = new System.Collections.Generic.HashSet<ChampionTrait>();
        for (var roll = 0f; roll < 1f; roll += 0.01f)
        {
            var (champion, trait) = RegionDanger.RollChampion(0.1f, 0f, 0f, roll);
            Assert.True(champion);
            traits.Add(trait);
        }
        Assert.DoesNotContain(ChampionTrait.None, traits);
        Assert.Equal(Enum.GetValues<ChampionTrait>().Length - 1, traits.Count);
    }

    [Fact]
    public void AChampionIsBiggerTougherAndHitsHarderAndItsTraitsDoWhatTheySay()
    {
        var goblin = new Goblin(EntityRegistry.Require("goblin"), new Vector3(8.5f, 2f, 8.5f), ammo: 0, spawnIn: false);
        var basePool = goblin.MaxHealth;
        var baseBlow = goblin.DangerDamage(10);
        var baseMove = goblin.MoveFactor;
        var baseHeight = goblin.BodyHeight;
        var baseWidth = goblin.BodyHalfWidth;

        goblin.SetDanger(0, champion: true, ChampionTrait.None);
        Assert.True(goblin.MaxHealth > basePool);
        Assert.True(goblin.DangerDamage(10) > baseBlow);
        Assert.True(goblin.BodyHeight > baseHeight);
        Assert.True(goblin.BodyHalfWidth > baseWidth);
        Assert.StartsWith("Champion", goblin.LabelName);
        Assert.Equal(10, goblin.ScaleDamage(10, Vector3.Zero));

        goblin.SetDanger(0, champion: true, ChampionTrait.Armored);
        Assert.True(goblin.ScaleDamage(10, Vector3.Zero) < 10);

        goblin.SetDanger(0, champion: true, ChampionTrait.Swift);
        Assert.True(goblin.MoveFactor > baseMove);

        // Fireproof shrugs off burning; anyone else catches fire
        goblin.SetDanger(0, champion: true, ChampionTrait.Fireproof);
        Assert.False(goblin.Effects.Apply(EffectNamed("burning"), 1f));
        goblin.SetDanger(0, champion: false, ChampionTrait.None);
        Assert.True(goblin.Effects.Apply(EffectNamed("burning"), 1f));

        // An ordinary mob never keeps a trait
        goblin.SetDanger(0, champion: false, ChampionTrait.Armored);
        Assert.Equal(ChampionTrait.None, goblin.Trait);
    }

    [Fact]
    public void ASearingOrChillingChampionsHitCarriesItsEffect()
    {
        var goblin = new Goblin(EntityRegistry.Require("goblin"), new Vector3(8.5f, 2f, 8.5f), ammo: 0, spawnIn: false);
        foreach (var (trait, effect) in new[]
                 {
                     (ChampionTrait.Searing, RegionDanger.BurningEffect), (ChampionTrait.Chilling, RegionDanger.ChillEffect),
                     (ChampionTrait.Venomous, RegionDanger.VenomEffect),
                 })
        {
            goblin.SetDanger(0, champion: true, trait);
            var target = new StubTarget(Vector3.Zero) { Effects = new StatusEffectSet() };
            RegionDanger.OnHit(goblin, target);
            Assert.True(target.Effects!.IsActive(StatusEffectRegistry.Require(effect)));
        }
    }

    [Fact]
    public void TheTierChampionAndTraitSurviveThePackAndTheWireAndAnOldEliteReadsAsAChampion()
    {
        foreach (var trait in Enum.GetValues<ChampionTrait>())
        foreach (var champion in new[] { false, true })
        for (var tier = 0; tier <= RegionDanger.MaxTier; tier++)
        {
            if (!champion && trait != ChampionTrait.None) continue;
            Assert.Equal((tier, champion, trait), RegionDanger.Unpack(RegionDanger.Pack(tier, champion, trait)));
        }

        // The byte an elite was saved as before champions: its trait in bits 2-3, no champion flag
        var oldVenomousElite = (byte)(2 | (3 << 2));
        Assert.Equal((2, true, ChampionTrait.Venomous), RegionDanger.Unpack(oldVenomousElite));

        using var writer = new PacketWriter(NetMessage.EntityList);
        var sent = new NetEntity(NetEntityKind.Goblin, 7, Vector3.One, 0f, 20, 0, 0, Vector3.Zero, 0,
            Danger: RegionDanger.Pack(2, true, ChampionTrait.Chilling));
        NetEntityCodec.Write(writer, sent);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.EntityList, reader.Message);
        var read = NetEntityCodec.Read(reader);
        Assert.Equal(sent.Danger, read.Danger);
    }

    private static StatusEffect EffectNamed(string name) => StatusEffectRegistry.Require(name);
}
