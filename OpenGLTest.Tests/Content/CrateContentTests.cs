using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Loot;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Outposts;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// What makes a crate a crate, for every crate block worldgen stands: it is mined, never shattered (no swing cuts
/// it, a punch or a blade's blow leaves it standing, an axe is quicker than a hand), it can never be held, and
/// breaking it spills planks and loot but never a crate. An ore crate holds its ore by its stage: heaped holds more
/// than filled to the rim, and a metal's crate lies only where that metal's veins do.
/// </summary>
public sealed class CrateContentTests
{
    public CrateContentTests() => TestContent.EnsureLoaded();

    private static readonly string[] Metals = ["copper", "tin", "lead", "iron", "silver", "gold"];

    private static IEnumerable<ushort> OreCrates() =>
        Metals.Append("coal").Select(metal => ContentRegistry.RequireBlock("ore_crate_" + metal).Id);

    private static IEnumerable<ushort> AllCrates() => CaveCrates.Kinds.Concat(OreCrates());

    private static List<ushort> Spill(ushort crate, byte state, int seed)
    {
        var loot = new List<ushort>();
        var type = BlockType.ById[crate];
        Assert.NotNull(type.LootTable);
        type.LootTable!.Roll(new LootContext(0, 0, 0, State: state), loot, new Random(seed));
        return loot;
    }

    [Fact]
    public void ACrateIsMinedAndNeverShattered()
    {
        var sword = ContentRegistry.RequireItem("bronze_sword");
        var axe = ContentRegistry.RequireItem("copper_axe");
        foreach (var crate in AllCrates())
        {
            var type = BlockType.ById[crate];
            Assert.False(type.CutBySwings, $"{type.Name} is cut by a swing");
            var hardness = Mining.HardnessOf(crate, 0);
            // Several blows by hand and with a blade; a bare hand still gets through
            Assert.True(Mining.HitDamage(crate, null) > 0f, $"{type.Name} cannot be mined by hand");
            Assert.True(hardness >= 3f * Mining.HitDamage(crate, null), $"{type.Name} breaks in a punch or two");
            Assert.True(hardness > Mining.HitDamage(crate, sword), $"{type.Name} breaks at one blow of a sword");
            // An axe is the quick way
            double Seconds(VoxelEngine.Items.Item? held) =>
                Math.Ceiling(hardness / Mining.HitDamage(crate, held)) * Mining.BlockHitGapSeconds(held);
            Assert.True(Seconds(axe) < Seconds(null), $"an axe is no quicker than a hand on {type.Name}");
        }
    }

    [Fact]
    public void ABrokenCrateSpillsPlanksAndLootButNeverACrate()
    {
        var plank = ContentRegistry.RequireItem("plank").Id;
        var crates = AllCrates().ToHashSet();
        foreach (var crate in crates)
        {
            Assert.False(BlockType.ById[crate].HasItem, $"{BlockType.ById[crate].Name} can be held");
            var other = 0;
            for (var seed = 0; seed < 60; seed++)
            {
                var loot = Spill(crate, 0, seed);
                Assert.Contains(plank, loot);
                Assert.DoesNotContain(loot, crates.Contains);
                other += loot.Count(id => id != plank);
            }
            Assert.True(other > 0, $"{BlockType.ById[crate].Name} never holds anything");
        }
    }

    [Fact]
    public void AHeapedOreCrateHoldsMoreOfItsOreThanOneFilledToTheRim()
    {
        var plank = ContentRegistry.RequireItem("plank").Id;
        foreach (var crate in OreCrates())
        {
            int heaped = 0, rim = 0;
            var ores = new HashSet<ushort>();
            for (var seed = 0; seed < 80; seed++)
            {
                var full = Spill(crate, 0, seed).Where(id => id != plank).ToList();
                var low = Spill(crate, 1, seed).Where(id => id != plank).ToList();
                Assert.NotEmpty(low);
                ores.UnionWith(full);
                ores.UnionWith(low);
                heaped += full.Count;
                rim += low.Count;
            }
            Assert.Single(ores);
            Assert.True(heaped > rim, $"{BlockType.ById[crate].Name}: a heaped crate holds no more than one filled to the rim");
            // The stage is the whole state byte: both stages draw their own model
            Assert.NotSame(BlockType.ById[crate].ModelForState(0), BlockType.ById[crate].ModelForState(1));
        }
    }

    [Fact]
    public void AMetalsCrateLiesOnlyWhereItsVeinsDo()
    {
        var coal = ContentRegistry.RequireBlock("ore_crate_coal").Id;
        Assert.True(OutpostCrates.IsOreCrate(coal));
        Assert.All(OreCrates(), crate => Assert.True(OutpostCrates.IsOreCrate(crate)));
        Assert.All(CaveCrates.Kinds, crate => Assert.False(OutpostCrates.IsOreCrate(crate)));

        var seen = new HashSet<ushort>();
        for (var y = WorldGenerationConfig.BarrierTopY + 1; y <= 96; y += 3)
        for (var i = 0; i < 40; i++)
        {
            var crate = OutpostCrates.OresAt(y, (i + 0.5f) / 40f);
            Assert.True(OutpostCrates.FoundAt(crate, y), $"{BlockType.ById[crate].Name} at y {y}, where its ore has no veins");
            seen.Add(crate);
        }
        // Every metal turns up at some depth, and the deeper metals are absent near the surface
        Assert.Equal(Metals.Length, seen.Count);
        Assert.False(OutpostCrates.FoundAt(ContentRegistry.RequireBlock("ore_crate_gold").Id, WorldGenerationConfig.SeaLevel));
        Assert.False(OutpostCrates.FoundAt(ContentRegistry.RequireBlock("ore_crate_silver").Id, WorldGenerationConfig.SeaLevel));
    }
}
