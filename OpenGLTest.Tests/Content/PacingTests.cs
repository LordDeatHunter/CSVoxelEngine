using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Entities;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The progression pacing targets (docs/agents/recipes-and-metalworks.md, "Progression pacing": bronze in 1-2 hours, iron in 6-10, then
/// steel) as relations over the shipped content and the ore generators (PR-13). Digging: a tier's full kit costs more
/// mining (its ore chunks, each over how many of its band's cells hold that ore) than the tier below it along the
/// spine, and iron several times bronze. Chains: each tier past the first takes every step of the one it grows out of
/// and more. Bosses: a stand-and-trade model (the kit's damage per second against the boss's pool; the boss's
/// unjumpable blows, through the kit's armor, against the player's pool) where the zone's kit outlasts its boss (full
/// leather and a primitive dagger the Skeleton King, silver the sandworm), the kit below does not, and the margin widens
/// up the ladder. The per-zone mob rules are <see cref="ZoneLadderTests"/>.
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

    private static IEnumerable<string> KitItems(string metal) => Tools.Concat(Armor).Select(part => $"{metal}_{part}");

    // Each ore's point query and a 48-block slice at the top of its band (malachite has none: just under sea level)
    private static readonly Dictionary<string, (Func<int, int, int, bool> HasOre, int Top)> Deposits = new()
    {
        ["cassiterite_ore"] = (TinGenerator.HasOre, 0),
        ["malachite_ore"] = (MalachiteGenerator.HasOre, 0),
        ["galena_ore"] = ((x, y, z) => LayeredOres.Lead.HasOre(x, y, z), WorldGenerationConfig.LeadMaxY),
        ["hematite_ore"] = (HematiteGenerator.HasOre, WorldGenerationConfig.HematiteMaxY),
        ["argentite_ore"] = ((x, y, z) => LayeredOres.Silver.HasOre(x, y, z), WorldGenerationConfig.SilverMaxY),
        ["gold_ore"] = ((x, y, z) => LayeredOres.Gold.HasOre(x, y, z), WorldGenerationConfig.GoldMaxY),
        ["pentlandite_ore"] = ((x, y, z) => BiomeOres.Nickel.HasOre(x, y, z, Biome.Frozen), 0),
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
        double Dig(string metal) => Digging(walker.OfAll(KitItems(metal)), cells);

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
            var below = walker.OfAll(KitItems(lower)).Steps;
            var above = walker.OfAll(KitItems(upper)).Steps;
            Assert.True(below.IsProperSubsetOf(above), $"{lower} -> {upper}: {string.Join(",", below)} / {string.Join(",", above)}");
        }
        Assert.NotEmpty(walker.OfAll(KitItems("iron")).Steps.Except(walker.OfAll(KitItems("bronze")).Steps));
    }

    // A kit for the boss trade: a weapon and five worn pieces of one material
    private static Kit KitOf(string weapon, string metal) => Kit.Of(metal, weapon, Armor.Select(p => $"{metal}_{p}").ToArray());

    // How many times longer a kit lasts against a boss's unjumpable blows than the kill takes. The king's: the volley,
    // the eruption, the rain and the slam's shrapnel; the worm's: the chomp once a breach cycle and its three-blast spit.
    private static (float King, float Worm) Margins(Kit kit)
    {
        float Taken(int hit, float every) => ArmorRules.Reduce(hit, kit.Armor, DamageSource.Mob) / every;
        var king = Taken(MobConfig.SkeletonKingVolleyDamage, MobConfig.SkeletonKingVolleyCooldownSeconds)
                   + Taken(MobConfig.SkeletonKingEruptionDamage, MobConfig.SkeletonKingEruptionCooldownSeconds)
                   + Taken(MobConfig.SkeletonKingRainDamage, MobConfig.SkeletonKingRainCooldownSeconds)
                   + Taken(MobConfig.SkeletonKingSlamShrapnelDamage, MobConfig.SkeletonKingSlamCooldownSeconds);
        var worm = Taken(SandwormConfig.ChompDamage, SandwormConfig.ThumpSeconds + SandwormConfig.DashMaxSeconds)
                   + 3 * Taken(SandwormConfig.SpitDamage, SandwormConfig.SpitCooldownSeconds);
        var kingKill = EntityRegistry.Require("skeleton_king").MaxHealth / kit.DamagePerSecond;
        var wormKill = EntityRegistry.Require("sandworm").MaxHealth / kit.DamagePerSecond;
        return (kit.Health / king / kingKill, kit.Health / worm / wormKill);
    }

    [Fact]
    public void EachBossFallsToItsZonesKitButNotToTheKitBelowAndTheMarginWidensUpTheLadder()
    {
        // The tower's kit (full leather, a primitive dagger) outlasts the king; bare hands with a flint knife do not
        var tower = Kit.Of("leather", "obsidian_dagger", Armor.Select(p => $"leather_{p}").ToArray());
        var bare = Kit.Of("bare", "flint_knife");
        Assert.True(Margins(tower).King > 1f, $"tower kit vs king: {Margins(tower).King:0.00}");
        Assert.True(Margins(bare).King < 0.5f, $"bare vs king: {Margins(bare).King:0.00}");

        // The sandworm's zone kit (silver) outlasts it; the tower's kit is far short
        Assert.True(Margins(KitOf("silver_sword", "silver")).Worm > 1f, $"silver vs worm: {Margins(KitOf("silver_sword", "silver")).Worm:0.00}");
        Assert.True(Margins(tower).Worm < 0.5f, $"tower kit vs worm: {Margins(tower).Worm:0.00}");

        var previous = Margins(tower);
        foreach (var (weapon, metal) in new[] { ("bronze_sword", "bronze"), ("silver_sword", "silver"), ("iron_sword", "iron"), ("steel_sword", "steel") })
        {
            var margin = Margins(KitOf(weapon, metal));
            Assert.True(margin.King > previous.King && margin.Worm > previous.Worm, metal);
            previous = margin;
        }
    }
}
