using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Items;

/// <summary>
/// The rules gear adds on top of the pools: armor against each kind of blow, effect immunity, passives, rolled
/// modifiers and rarity, sets, and how the tooltip and the save carry them.
/// </summary>
public sealed class GearRulesTests
{
    public GearRulesTests() => TestContent.EnsureLoaded();

    private static GearItem Named(string sourceName) =>
        ItemRegistry.All.OfType<GearItem>().First(g => g.SourceName == sourceName);

    [Theory]
    [InlineData(DamageSource.Mob)]
    [InlineData(DamageSource.Fall)]
    [InlineData(DamageSource.Lava)]
    [InlineData(DamageSource.Cactus)]
    public void ArmorTakesPointsOffABlowButNeverBelowTheSourcesMinimum(DamageSource source)
    {
        var minimum = ArmorRules.MinDamage(source);
        Assert.True(minimum >= 1);

        Assert.True(ArmorRules.Reduce(10, GearConfig.ArmorCap, source) < 10);
        for (var armor = 0; armor <= GearConfig.ArmorCap; armor += 5)
        {
            var dealt = ArmorRules.Reduce(30, armor, source);
            Assert.True(dealt >= System.Math.Min(30, minimum));
            Assert.True(dealt <= 30);
            Assert.True(ArmorRules.Reduce(30, armor + 1, source) <= dealt, "more armor never means more damage");
        }
    }

    [Fact]
    public void RollsArePureFunctionsOfPieceRaritySeedAndTheirModifierCountFollowsRarity()
    {
        var cap = Named("bronze_cap");
        foreach (var rarity in System.Enum.GetValues<Rarity>())
        {
            var a = GearRoller.Roll(cap, rarity, 1234);
            var b = GearRoller.Roll(cap, rarity, 1234);
            Assert.Equal(a.Modifiers, b.Modifiers);
            Assert.Equal(a.Name, b.Name);
            Assert.Equal(GearConfig.ModifiersPerRarity[(int)rarity], a.Modifiers.Modifiers.Count);
            Assert.Equal(a.Modifiers.Modifiers.Count, a.Modifiers.Modifiers.Select(m => m.Stat).Distinct().Count());
        }
        var seeds = Enumerable.Range(0, 40).Select(s => GearRoller.Roll(cap, Rarity.Epic, (ulong)s).Modifiers).ToList();
        Assert.True(seeds.Distinct().Count() > 1, "different seeds should not all roll the same");
        Assert.Equal(cap.Name, GearRoller.Roll(cap, Rarity.Common, 7).Name);
    }

    [Fact]
    public void RolledModifiersAddToTheWearersStatsAndSurviveASave()
    {
        var inventory = Inventory.Empty();
        var cap = Named("bronze_cap");
        var rolled = GearRoller.Roll(cap, Rarity.Epic, 99);
        Assert.True(inventory.AddRolledGear(cap.Id, rolled));
        var instance = inventory.GearEntries()[0].InstanceId;
        inventory.Equipment.TryEquip((int)GearSlot.Head, instance);

        var plain = GearStatsCalculator.Compute([new ItemStack(1, cap)]);
        Assert.NotEqual(plain, inventory.Equipment.Stats);

        var restored = Inventory.Empty();
        restored.Import(inventory.Export());
        var stack = restored.GetToolStack(instance)!;
        Assert.Equal(rolled.Modifiers, stack.Get<ModifiersComponent>());
        Assert.Equal(rolled.Name, stack.ResolvedName);
        Assert.Equal(inventory.Equipment.Stats, restored.Equipment.Stats);
    }

    [Fact]
    public void ASavedRollWithAnAbsurdValueOrUnknownStatIsClampedOrDropped()
    {
        var inventory = Inventory.Empty();
        var cap = Named("bronze_cap");
        inventory.AddRolledGear(cap.Id, GearRoller.Roll(cap, Rarity.Rare, 5));
        var data = inventory.Export();
        data.Tools![0].Rolled!.Modifiers = [
            new() { Stat = "maxHealth", Value = 1_000_000f },
            new() { Stat = "teleportation", Value = 5f },
        ];

        var restored = Inventory.Empty();
        restored.Import(data);
        var mods = restored.GetToolStack(data.Tools[0].InstanceId!.Value)!.Get<ModifiersComponent>().Modifiers;
        Assert.Single(mods);
        Assert.True(mods[0].Value <= GearRoller.MaxModifierValue(GearStat.MaxHealth, GearSlot.Head));
    }

    [Fact]
    public void AnOldSavesOverblownRingLoadsTamedAndItsTooltipShowsTheTamedValue()
    {
        // A ring rolled under the old rules: +16% damage, far past what a ring rolls now
        var inventory = Inventory.Empty();
        var ring = Named("copper_ring");
        inventory.AddRolledGear(ring.Id, GearRoller.Roll(ring, Rarity.Legendary, 5));
        var data = inventory.Export();
        data.Tools![0].Rolled!.Modifiers = [new() { Stat = "attackDamage", Value = 0.16f }];

        var restored = Inventory.Empty();
        restored.Import(data);
        var stack = restored.GetToolStack(data.Tools[0].InstanceId!.Value)!;
        var mod = Assert.Single(stack.Get<ModifiersComponent>().Modifiers);
        var max = GearRoller.MaxModifierValue(GearStat.AttackDamage, GearSlot.Accessory);
        Assert.Equal(max, mod.Value);
        Assert.True(max < 0.16f);
        Assert.Contains(GearText.Line(mod), ItemTooltip.Lines(ring.Id, stack));
    }
}
