using System.Linq;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Items;
using VoxelEngine.Player;
using VoxelEngine.Player.Climate;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Player.Climate;

/// <summary>
/// Climate protection is data on <c>equip</c> (<see cref="GearStatsCalculator.Climate"/>): worn shares sum and clamp;
/// the leather set worn whole is full warmth and any piece short of it is not; no other armor set is warm and only the
/// rimesteel set cools, fully, in every heat; the rime amulet cools fully in the scorchlands and only partly deep; and
/// the Frostward charm wards off frost magic but not the weather's cold, which hits on its own and never sets the
/// frostburn effect; the heat and the cold both bypass armor and spare a creative player.
/// </summary>
public sealed class ClimateProtectionTests
{
    private static readonly string[] Pieces = ["cap", "tunic", "pants", "boots", "gloves"];

    public ClimateProtectionTests() => TestContent.EnsureLoaded();

    private static Inventory Wearing(params string[] items)
    {
        var inventory = Inventory.Empty();
        foreach (var name in items)
        {
            var id = ContentRegistry.ItemIds[name];
            Assert.True(inventory.Add(id));
            var instance = inventory.GearEntries().Last(e => e.ItemId == id).InstanceId;
            Assert.True(inventory.Equipment.TryEquipAuto(instance), $"{name} could not be worn");
        }
        return inventory;
    }

    private static string[] Set(string metal) => Pieces.Select(p => $"{metal}_{p}").ToArray();

    [Fact]
    public void TheWholeLeatherSetIsFullWarmthAndAnyPieceShortIsNot()
    {
        Assert.Equal(1f, Wearing(Set("leather")).Equipment.Climate.Warmth, 3);
        foreach (var missing in Pieces)
        {
            var partial = Set("leather").Where(p => p != $"leather_{missing}").ToArray();
            var warmth = Wearing(partial).Equipment.Climate.Warmth;
            Assert.InRange(warmth, 0.01f, 0.999f);
        }
    }

    [Fact]
    public void SharesSumAndClampToFull()
    {
        var both = Wearing([.. Set("leather"), "frost_charm"]).Equipment.Climate;
        Assert.Equal(1f, both.Warmth, 3);
        var protection = ClimateProtection.None.Plus(0.7f, 0.2f, 0.2f).Plus(0.7f, 0.9f, 0.1f);
        Assert.Equal(new ClimateProtection(1f, 1f, 0.3f), protection);
    }

    [Fact]
    public void OnlyLeatherAndFurAreWarmAndOnlyRimesteelCools()
    {
        foreach (var gear in ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Visible && g.Info.SetName is { } s && s is not ("leather" or "centipede" or "yeti_fur")))
            Assert.True(gear.Info.Climate.Warmth == 0f, $"{gear.Name} is warm");
        foreach (var gear in ItemRegistry.All.OfType<GearItem>().Where(g => g.Info.Visible && g.Info.SetName != "rimesteel"))
            Assert.True(gear.Info.Climate.Cooling == 0f && gear.Info.Climate.DeepCooling == 0f, $"{gear.Name} cools");

        Assert.Equal(1f, Wearing(Set("centipede")).Equipment.Climate.Warmth, 3);
        var rimesteel = Wearing(Set("rimesteel")).Equipment.Climate;
        Assert.Equal(1f, rimesteel.CoolingAgainst(HeatLevel.Scorch), 3);
        Assert.Equal(1f, rimesteel.CoolingAgainst(HeatLevel.Deep), 3);
    }

    [Fact]
    public void TheRimeAmuletCoolsTheScorchlandsFullyAndTheDeepHeatOnlyPartly()
    {
        var amulet = Wearing("rime_amulet").Equipment.Climate;
        Assert.Equal(1f, amulet.CoolingAgainst(HeatLevel.Scorch), 3);
        Assert.InRange(amulet.CoolingAgainst(HeatLevel.Deep), 0.01f, 0.99f);
    }

    [Fact]
    public void RimesteelSitsAboveSteelAndUnderMagmasteel()
    {
        static (int Armor, int Health) Totals(string metal)
        {
            var stats = Wearing(Set(metal)).Equipment.Stats;
            return (stats.Armor, stats.MaxHealth);
        }
        var steel = Totals("steel");
        var rime = Totals("rimesteel");
        var magma = Totals("magmasteel");
        Assert.True(rime.Armor >= steel.Armor && rime.Health >= steel.Health && rime != steel, "rimesteel is not above steel");
        Assert.True(rime.Armor <= magma.Armor && rime.Health <= magma.Health && rime != magma, "rimesteel is not under magmasteel");
    }

    [Fact]
    public void TheFrostwardCharmWardsOffFrostMagicButNotTheWeather()
    {
        var health = new PlayerHealth();
        health.ApplyGear(Wearing("frost_charm").Equipment, simulatesMana: true);
        var frostburn = StatusEffectRegistry.Require(FrostVignette.FrostburnEffect);

        // A spell's or a mob's frostburn is refused
        Assert.False(health.Effects.Apply(frostburn, 1f));

        // The weather still bites through it: its own cold hits, never the frostburn effect
        var frozen = new ClimateConditions(HeatLevel.None, ColdLevel.Frozen);
        for (var t = 0f; t < 600f && health.LastSource != DamageSource.Cold; t += 0.05f)
            health.UpdateClimate(0.05f, frozen, immune: false);
        Assert.Equal(DamageSource.Cold, health.LastSource);
        Assert.False(health.Effects.IsActive(frostburn));
    }

    [Fact]
    public void TheWeathersColdNeverSetsTheFrostburnEffectSoItsDamageNeverStacks()
    {
        var health = new PlayerHealth();
        var frostburn = StatusEffectRegistry.Require(FrostVignette.FrostburnEffect);
        var frozen = new ClimateConditions(HeatLevel.None, ColdLevel.Frozen, Night: true);
        for (var t = 0f; t < 120f && !health.IsDead; t += 0.05f)
        {
            health.UpdateClimate(0.05f, frozen, immune: false);
            Assert.False(health.Effects.IsActive(frostburn));
        }
        Assert.True(health.Health < health.Max);
    }

    [Fact]
    public void TheHeatBypassesArmorAndCreativeIsSpared() => ClimateBypassesArmor(new ClimateConditions(HeatLevel.Deep, ColdLevel.None),
        DamageSource.Heat);

    [Fact]
    public void TheColdBypassesArmorAndCreativeIsSpared() => ClimateBypassesArmor(new ClimateConditions(HeatLevel.None, ColdLevel.Frozen),
        DamageSource.Cold);

    private static void ClimateBypassesArmor(ClimateConditions deep, DamageSource source)
    {
        var armored = new PlayerHealth();
        armored.ApplyGear(Wearing(Set("steel")).Equipment, simulatesMana: true);
        var bare = new PlayerHealth();
        var creative = new PlayerHealth();
        var (armoredStart, bareStart) = (armored.Health, bare.Health);
        // Until the bare body has lost some health but is still alive, so both took the same blows
        while (bare.Health > bare.Max / 2)
        {
            armored.UpdateClimate(0.05f, deep, immune: false);
            bare.UpdateClimate(0.05f, deep, immune: false);
            creative.UpdateClimate(0.05f, deep, immune: true);
        }
        Assert.False(bare.IsDead);
        Assert.Equal(bareStart - bare.Health, armoredStart - armored.Health);
        Assert.Equal(source, bare.LastSource);
        Assert.Equal(PlayerHealth.MaxHealth, creative.Health);
        Assert.Equal(0f, creative.Exposure.Heat + creative.Exposure.Cold);
    }
}
