using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The progression pacing targets (docs/agents/recipes-and-metalworks.md, bronze in 1-2 hours, the tower just after copper, iron in 6-10, then
/// steel) as relations over the shipped content and the ore generators (PR-13). Digging: a tier's full kit costs more
/// mining (its ore chunks, each over how many of its band's cells hold that ore) than the tier below it along the
/// spine, and iron several times bronze. Chains: each tier past the first takes every step of the one it grows out of
/// and more. Bosses: a stand-and-trade model (the player's sword DPS against the boss's pool; the boss's
/// unjumpable blows, through the set's armor, against the player's pool) where bronze outlasts the Skeleton King (his
/// tower comes just after copper) but not comfortably the sandworm, iron outlasts both, and the margin widens up the
/// ladder.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PacingTests
{
    public PacingTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    private static readonly string[] Tools = ["pickaxe", "axe", "sword"];
    private static readonly string[] Armor = ["cap", "tunic", "pants", "boots", "gloves"];

    private static IEnumerable<string> Kit(string metal) => Tools.Concat(Armor).Select(part => $"{metal}_{part}");

    // Each ore's point query and a 48-block slice at the top of its band (malachite has none: just under sea level)
    private static readonly Dictionary<string, (Func<int, int, int, bool> HasOre, int Top)> Deposits = new()
    {
        ["cassiterite_ore"] = (TinGenerator.HasOre, 0),
        ["malachite_ore"] = (MalachiteGenerator.HasOre, 0),
        ["galena_ore"] = ((x, y, z) => LayeredOres.Lead.HasOre(x, y, z), WorldGenerationConfig.LeadMaxY),
        ["hematite_ore"] = (HematiteGenerator.HasOre, WorldGenerationConfig.HematiteMaxY),
        ["argentite_ore"] = ((x, y, z) => LayeredOres.Silver.HasOre(x, y, z), WorldGenerationConfig.SilverMaxY),
        ["gold_ore"] = ((x, y, z) => LayeredOres.Gold.HasOre(x, y, z), WorldGenerationConfig.GoldMaxY),
    };

    // Cells dug per ore chunk found, by ore id
    private static Dictionary<ushort, double> CellsPerChunk() => Deposits.ToDictionary(
        d => ContentRegistry.RequireItem(d.Key).Id,
        d =>
        {
            var (hasOre, top) = d.Value;
            var found = 0;
            for (var x = 0; x < 96; x++)
            for (var z = 0; z < 96; z++)
            for (var y = top - 48; y < top; y++)
                if (hasOre(x, y, z)) found++;
            Assert.True(found > 0, d.Key);
            return 96.0 * 96 * 48 / found;
        });

    private static double Digging(RawOreCost.Cost cost, Dictionary<ushort, double> cellsPerChunk) =>
        cost.ByOre.Sum(ore => ore.Value * cellsPerChunk[ore.Key]);

    [Fact]
    public void EveryRawOreIsDugFromADeposit()
    {
        var ores = RawOreCost.OreCrushes.Select(r => r.InputId).ToHashSet();
        Assert.Subset(Deposits.Keys.Select(name => ContentRegistry.RequireItem(name).Id).ToHashSet(), ores);
    }

    [Fact]
    public void EachTierAlongTheSpineCostsMoreDiggingAndIronSeveralTimesBronze()
    {
        var walker = new RawOreCost();
        var cells = CellsPerChunk();
        double Dig(string metal) => Digging(walker.OfAll(Kit(metal)), cells);

        var spine = new[] { "copper", "bronze", "silver", "iron" };
        for (var i = 1; i < spine.Length; i++)
            Assert.True(Dig(spine[i]) > Dig(spine[i - 1]), $"{spine[i]} over {spine[i - 1]}");
        Assert.True(Dig("steel") >= Dig("iron"));

        // The 1-2 h vs 6-10 h target: iron's kit takes several times bronze's digging, before its depth and its longer
        // chain (the bloomery, coke, the anvil) add their own time
        var ratio = Dig("iron") / Dig("bronze");
        Assert.InRange(ratio, 2.5, 10.0);
    }

    [Fact]
    public void EachTierTakesEveryStepOfTheOneItGrowsOutOfAndMore()
    {
        var walker = new RawOreCost();
        foreach (var (lower, upper) in new[] { ("copper", "bronze"), ("tin", "bronze"), ("iron", "steel") })
        {
            var below = walker.OfAll(Kit(lower)).Steps;
            var above = walker.OfAll(Kit(upper)).Steps;
            Assert.True(below.IsProperSubsetOf(above), $"{lower} -> {upper}: {string.Join(",", below)} / {string.Join(",", above)}");
        }
        Assert.NotEmpty(walker.OfAll(Kit("iron")).Steps.Except(walker.OfAll(Kit("bronze")).Steps));
    }

    [Fact]
    public void BronzeOutlastsTheKingAndIronTheWormToo()
    {
        var kingHp = EntityRegistry.Require("skeleton_king").MaxHealth;
        var wormHp = EntityRegistry.Require("sandworm").MaxHealth;
        var previous = (King: 0f, Worm: 0f);
        foreach (var metal in new[] { "bronze", "silver", "iron", "steel" })
        {
            var stats = GearStatsCalculator.Compute(Armor.Select(p => new ItemStack(1, ContentRegistry.RequireItem($"{metal}_{p}"))));
            var dps = WeaponPace.DamagePerSecond(ContentRegistry.RequireItem($"{metal}_sword")) * stats.DamageFactor
                      * stats.AttackSpeedFactor;
            float pool = PlayerHealth.MaxHealth + stats.MaxHealth;
            float Taken(int hit, float every) => ArmorRules.Reduce(hit, stats.Armor, DamageSource.Mob) / every;

            // The blows a player cannot simply jump (the slam and the dive shockwave can be): the volley, the eruption,
            // the rain and the slam's shrapnel; the worm's chomp once a breach cycle and its three-blast spit
            var king = Taken(MobConfig.SkeletonKingVolleyDamage, MobConfig.SkeletonKingVolleyCooldownSeconds)
                       + Taken(MobConfig.SkeletonKingEruptionDamage, MobConfig.SkeletonKingEruptionCooldownSeconds)
                       + Taken(MobConfig.SkeletonKingRainDamage, MobConfig.SkeletonKingRainCooldownSeconds)
                       + Taken(MobConfig.SkeletonKingSlamShrapnelDamage, MobConfig.SkeletonKingSlamCooldownSeconds);
            var worm = Taken(SandwormConfig.ChompDamage, SandwormConfig.ThumpSeconds + SandwormConfig.DashMaxSeconds)
                       + 3 * Taken(SandwormConfig.SpitDamage, SandwormConfig.SpitCooldownSeconds);

            // Margin: how long the player lasts over how long the kill takes
            var margin = (King: pool / king / (kingHp / dps), Worm: pool / worm / (wormHp / dps));
            Assert.True(margin.King > previous.King && margin.Worm > previous.Worm, metal);
            previous = margin;

            if (metal == "bronze") Assert.True(margin.King > 1f && margin.Worm < 1.25f, "bronze beats the king, the worm is tight");
            if (metal == "iron") Assert.True(margin.King > 1f && margin.Worm > 1f, "iron is comfortable");
        }
    }
}
