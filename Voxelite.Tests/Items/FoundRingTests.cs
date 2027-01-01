using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using VoxelEngine.Player.Climate;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// The chest rings (the <c>chest_rings</c> tag) and the trinket stacking rule: a chest ring is only ever found, a ring
/// crafted from chest rings gives about what its parts give together, no more; worn together, accessories never stack
/// a bonus (<see cref="GearInfo.Unique"/>); and the chests that hold the rings give low odds, a hard place's treasure
/// chest better ones than its plain chests.
/// </summary>
public sealed class FoundRingTests
{
    public FoundRingTests() => TestContent.EnsureLoaded();

    private static List<GearItem> ChestRings() =>
        ContentRegistry.Tags["chest_rings"].Select(id => ItemRegistry.TryGet(id)).OfType<GearItem>().ToList();

    private static List<GearItem> Accessories() =>
        ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Slot == GearSlot.Accessory).ToList();

    // Every recipe that sets two or more chest rings in one
    private static List<(GearItem Ring, List<GearItem> Parts)> CraftedFromChestRings()
    {
        var chest = ChestRings().Select(r => r.Id).ToHashSet();
        return ContentRegistry.CraftingRecipes
            .Select(r => (Ring: ItemRegistry.TryGet(r.ResultId) as GearItem,
                Parts: r.Ingredients.Where(i => chest.Contains(i.Id)).Select(i => (GearItem)ItemRegistry.TryGet(i.Id)!).ToList()))
            .Where(c => c.Ring != null && c.Parts.Count >= 2)
            .Select(c => (c.Ring!, c.Parts)).ToList();
    }

    private static bool Drops(LootTable table, ushort id) =>
        table.AllEntries().Any(e => e.Item == id || (e.Nested != null && Drops(e.Nested, id)));

    private static GearStats Worn(params Item[] items) =>
        GearStatsCalculator.Compute(items.Select((item, i) => new ItemStack(i + 1, item)));

    private static ClimateProtection WornClimate(params Item[] items) =>
        GearStatsCalculator.Climate(items.Select((item, i) => new ItemStack(i + 1, item)));

    [Fact]
    public void AChestRingIsFoundInChestsAndNeverCrafted()
    {
        var rings = ChestRings();
        Assert.NotEmpty(rings);
        foreach (var ring in rings)
        {
            Assert.Equal(GearSlot.Accessory, ring.Info.Slot);
            Assert.True(ring.Info.HasBonus, $"{ring.Name} gives nothing");
            Assert.Null(ContentRegistry.RecipeForResult(ring.Id));
            Assert.Null(ContentRegistry.WorkRecipeForResult(ring.Id));
            Assert.True(ContentRegistry.LootTables.Values.Any(t => Drops(t, ring.Id)), $"{ring.Name} is in no loot table");
        }
    }

    [Fact]
    public void ARingCraftedFromChestRingsGivesAboutWhatItsPartsGiveNoMore()
    {
        var crafted = CraftedFromChestRings();
        Assert.NotEmpty(crafted);
        foreach (var (ring, parts) in crafted)
        {
            // Made only at an upgraded station
            Assert.NotNull(((CraftingRecipe)ContentRegistry.RecipeForResult(ring.Id)!).Upgrade);
            var whole = Worn(ring);
            foreach (var stat in Enum.GetValues<GearStat>())
            {
                var own = Value(whole, stat);
                var sum = parts.Sum(p => Value(Worn(p), stat));
                var best = parts.Max(p => Value(Worn(p), stat));
                Assert.True(own <= sum + 1e-4f, $"{ring.Name} {stat} {own} over its parts' {sum}");
                // It frees a slot: each part's bonus is (about) kept, never far under the better part
                Assert.True(own >= best * 0.8f - 1e-4f, $"{ring.Name} {stat} {own} far under its part's {best}");
            }
            // Worn beside a part, it adds nothing that part had
            foreach (var part in parts)
                Assert.Equal(whole, Worn(ring, part));
        }
    }

    [Fact]
    public void AnAccessoryNeverStacksABonusWithAnotherOne()
    {
        var accessories = Accessories();
        foreach (var ring in accessories)
        {
            Assert.True(ring.Info.Unique);
            Assert.Equal(Worn(ring), Worn(ring, ring, ring, ring));
            Assert.Equal(WornClimate(ring), WornClimate(ring, ring));
        }
        // Two different accessories sharing a stat: only the stronger counts, per stat and per climate share
        foreach (var a in accessories)
        foreach (var b in accessories)
        {
            var together = Worn(a, b);
            foreach (var stat in Enum.GetValues<GearStat>())
                Assert.Equal(Math.Max(Value(Worn(a), stat), Value(Worn(b), stat)), Value(together, stat), 4);
            Assert.Equal(Math.Max(WornClimate(a).Warmth, WornClimate(b).Warmth), WornClimate(a, b).Warmth, 4);
            Assert.Equal(Math.Max(WornClimate(a).Cooling, WornClimate(b).Cooling), WornClimate(a, b).Cooling, 4);
        }
        // Armor is no trinket: a body piece still adds to a ring's bonus
        var armor = ItemRegistry.All.OfType<GearItem>().First(g => g.Info.Slot == GearSlot.Chest && Worn(g).Armor > 0);
        var ring2 = accessories.First(r => Worn(r).Armor > 0);
        Assert.Equal(Worn(armor).Armor + Worn(ring2).Armor, Worn(armor, ring2).Armor);
    }

    [Fact]
    public void ATrinketsTooltipSaysItDoesNotStack()
    {
        foreach (var ring in Accessories().Where(a => a.Info.HasBonus))
            Assert.Contains(GearText.UniqueLine, ItemTooltip.Lines(ring.Id, new ItemStack(1, ring)));
    }

    [Fact]
    public void RingChestsGiveLowOddsAndAHardPlacesTreasureBetterOnes()
    {
        var ringIds = ChestRings().Select(r => r.Id).ToHashSet();
        var holders = ContentRegistry.LootTables.Values.Where(t => ringIds.Any(id => Drops(t, id))).ToList();
        Assert.NotEmpty(holders);
        // The treasure chest of each hard place and the plain chest of the same place
        var pairs = new[]
        {
            ("catacomb_reliquary", "ruin_catacomb"), ("forge_vault", "ruin_forge_hall"), ("citadel_vault", "ruin_citadel"),
            ("hideout_stash", "ruin_hideout"), ("igloo_hoard", "igloo"), ("pyramid_treasury", "pyramid_reward"),
            ("garden_treasury", "garden_room"), ("sky_heirloom", "sky_home"), ("shrine_treasure", "shrine_room"),
        };
        var treasures = pairs.Select(p => p.Item1).ToHashSet();
        foreach (var table in holders.Where(t => !treasures.Contains(t.Name) && !t.Name.Contains("rings")))
            Assert.True(RingOdds(table, ringIds) <= 0.25f, $"{table.Name}: {RingOdds(table, ringIds):0.00} a chest");
        foreach (var (treasure, plain) in pairs)
        {
            var rich = RingOdds(ContentRegistry.LootTables[treasure], ringIds);
            var poor = RingOdds(ContentRegistry.LootTables[plain], ringIds);
            Assert.True(rich > poor * 1.5f, $"{treasure} {rich:0.00} against {plain} {poor:0.00}");
        }
    }

    // The share of chests rolled from the table that hold a unique ring
    private static float RingOdds(LootTable table, HashSet<ushort> rings)
    {
        const int Rolls = 6000;
        var random = new Random(7);
        var stacks = new List<LootStack>();
        var hits = 0;
        for (var i = 0; i < Rolls; i++)
        {
            stacks.Clear();
            table.RollStacks(new LootContext(0, 0, 0), stacks, random);
            if (stacks.Any(s => rings.Contains(s.Item))) hits++;
        }
        return hits / (float)Rolls;
    }

    private static float Value(GearStats stats, GearStat stat) => stat switch
    {
        GearStat.Armor => stats.Armor,
        GearStat.MaxHealth => stats.MaxHealth,
        GearStat.MaxMana => stats.MaxMana,
        GearStat.ManaRegen => stats.ManaRegen,
        GearStat.MoveSpeed => stats.MoveSpeed,
        GearStat.MiningSpeed => stats.MiningSpeed,
        GearStat.AttackSpeed => stats.AttackSpeed,
        GearStat.AttackDamage => stats.AttackDamage,
        GearStat.UndeadDamage => stats.UndeadDamage,
        GearStat.HealthRegen => stats.HealthRegen,
        _ => stats.Healing,
    };
}
