using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Loot;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The metal ladder as relations over the shipped items: each tool metal mines at least as
/// hard and hits at least as hard as the one below it, each widens the gate of the one below, the ring-made armor
/// sets rise with it, gold is the weak, fast exception, and each ore asks for the tier the ladder puts it at; and the
/// tower's own gates (its workbench upgrade) never lock the kit that beats it: the bench, the handsaw, the leather set
/// and the primitive daggers are all made without one. Gates past the tower are allowed (adventure and automation are
/// one road, see "Progression pacing").
/// </summary>
public sealed class ProgressionLadderTests
{
    public ProgressionLadderTests() => TestContent.EnsureLoaded();

    /// <summary>The tool metals, weakest first.</summary>
    private static readonly string[] Ladder = ["tin", "copper", "lead", "bronze", "silver", "iron", "steel"];

    /// <summary>The metals with a ring-made or forged five-piece armor set, weakest first.</summary>
    private static readonly string[] ArmorLadder = ["lead", "bronze", "silver", "iron", "steel"];

    private static readonly string[] Pieces = ["cap", "tunic", "pants", "boots", "gloves"];

    private static Item ItemOf(string name) => ContentRegistry.RequireItem(name);

    private static ushort BlockOf(string name) => ContentRegistry.RequireBlock(name).Id;

    private static float SetArmor(string metal) =>
        Pieces.Sum(piece => ((GearItem)ItemOf($"{metal}_{piece}")).Info.Modifiers
            .Where(m => m.Stat == GearStat.Armor).Sum(m => m.Value));

    [Fact]
    public void EachToolMetalOutranksTheOneBelowIt()
    {
        for (var i = 1; i < Ladder.Length; i++)
        {
            var (lower, upper) = (Ladder[i - 1], Ladder[i]);
            foreach (var tool in new[] { "pickaxe", "axe" })
                Assert.True(ItemOf($"{upper}_{tool}").ToolPower > ItemOf($"{lower}_{tool}").ToolPower, $"{upper} {tool} over {lower}");
            Assert.True(ItemOf($"{upper}_sword").EntityDamage > ItemOf($"{lower}_sword").EntityDamage, $"{upper} sword over {lower}");

            // A higher tier only widens the gate, over every block
            var lowerPick = ItemOf($"{lower}_pickaxe");
            var upperPick = ItemOf($"{upper}_pickaxe");
            foreach (var block in BlockType.Types.Values.Where(b => Mining.CanMine(b.Id, lowerPick)))
                Assert.True(Mining.CanMine(block.Id, upperPick), $"{upper} mines {block.Name} as {lower} does");
        }
    }

    [Fact]
    public void TheEarlyDaggersClimbInSmallStepsAndCopperInALargerOne()
    {
        // Obsidian is a bit rarer than flint, the crab's claw comes at about obsidian's time, copper takes metalworking
        var daggers = new[] { "flint_knife", "obsidian_dagger", "sharp_crab_claw", "copper_dagger" }.Select(ItemOf).ToArray();
        foreach (var (measure, of) in new (string, System.Func<Item, float>)[]
                 { ("a hit", WeaponPace.AverageHit), ("a second", WeaponPace.DamagePerSecond) })
        {
            float Step(int upper) => of(daggers[upper]) - of(daggers[upper - 1]);
            Assert.True(Step(2) > 0f, $"the claw over obsidian, {measure}: {Step(2)}");
            Assert.True(Step(1) > Step(2), $"obsidian over flint, {measure}: {Step(1)}, the claw's step {Step(2)}");
            Assert.True(Step(3) > Step(1), $"copper over the claw, {measure}: {Step(3)}, obsidian's step {Step(1)}");
        }

        // None makes up for its place by reaching farther, and the copper one hits lighter than the sword and the brood dagger
        for (var i = 1; i < daggers.Length; i++)
            Assert.True(Combat.ReachOf(daggers[i]) >= Combat.ReachOf(daggers[i - 1]), $"{daggers[i].Name} is outreached");
        foreach (var better in new[] { "copper_sword", "brood_dagger" })
            Assert.True(WeaponPace.AverageHit(daggers[^1]) < WeaponPace.AverageHit(ItemOf(better)), better);
    }

    [Fact]
    public void EachMetalsDaggerOutranksTheOneBelowItAndHitsLighterThanItsOwnSword()
    {
        string[] ladder = [.. Ladder, "vulcanite", "magmasteel"];
        for (var i = 1; i < ladder.Length; i++)
            Assert.True(WeaponPace.AverageHit(ItemOf($"{ladder[i]}_dagger")) > WeaponPace.AverageHit(ItemOf($"{ladder[i - 1]}_dagger")),
                $"{ladder[i]} dagger over {ladder[i - 1]}");

        foreach (var metal in ladder.Append("gold"))
        {
            var dagger = ItemOf($"{metal}_dagger");
            var sword = ItemOf(metal == "vulcanite" ? "bleeding_edge" : $"{metal}_sword");
            Assert.True(WeaponPace.AverageHit(dagger) < WeaponPace.AverageHit(sword), $"{metal} dagger under its sword");
            Assert.True(Combat.ReachOf(dagger) < Combat.ReachOf(sword), $"{metal} dagger reaches short of its sword");
            Assert.True(ContentRegistry.IsInTag("knife", dagger.Id), $"{metal} dagger works as a knife");
        }
    }

    [Fact]
    public void EachArmorSetOutranksTheOneBelowIt()
    {
        for (var i = 1; i < ArmorLadder.Length; i++)
            Assert.True(SetArmor(ArmorLadder[i]) > SetArmor(ArmorLadder[i - 1]),
                $"{ArmorLadder[i]} armor over {ArmorLadder[i - 1]}");
    }

    [Fact]
    public void SteelSitsUnderVulcanitesToolsAndMagmasteelsArmor()
    {
        foreach (var tool in new[] { "pickaxe", "axe" })
            Assert.True(ItemOf($"vulcanite_{tool}").ToolPower > ItemOf($"steel_{tool}").ToolPower, tool);
        Assert.True(ItemOf("bleeding_edge").EntityDamage > ItemOf("steel_sword").EntityDamage);
        Assert.True(ItemOf("magmasteel_sword").EntityDamage > ItemOf("steel_sword").EntityDamage);
        foreach (var piece in Pieces)
            Assert.True(PieceArmor($"magmasteel_{piece}") > PieceArmor($"steel_{piece}"), piece);
    }

    private static float PieceArmor(string name) =>
        ((GearItem)ItemOf(name)).Info.Modifiers.Where(m => m.Stat == GearStat.Armor).Sum(m => m.Value);

    [Fact]
    public void GoldIsAWeakButFastToolMetal()
    {
        var gold = ItemOf("gold_pickaxe");
        var copper = ItemOf("copper_pickaxe");
        Assert.True(gold.ToolPower < copper.ToolPower);
        Assert.True(gold.HitDelayMs < ItemOf("iron_pickaxe").HitDelayMs);
        Assert.True(ItemOf("gold_sword").EntityDamage < ItemOf("copper_sword").EntityDamage);
        Assert.DoesNotContain(ItemRegistry.All.OfType<GearItem>(), item => item.Info.SetName == "gold");
    }

    [Fact]
    public void EachOreAsksForTheTierItsMetalSitsAbove()
    {
        // Lead ore opens with copper; iron (hematite) waits for lead, silver ore for bronze
        Assert.False(Mining.CanMine(BlockOf("galena_ore"), ItemOf("tin_pickaxe")));
        Assert.True(Mining.CanMine(BlockOf("galena_ore"), ItemOf("copper_pickaxe")));
        Assert.False(Mining.CanMine(BlockOf("hematite_ore"), ItemOf("copper_pickaxe")));
        Assert.True(Mining.CanMine(BlockOf("hematite_ore"), ItemOf("lead_pickaxe")));
        Assert.False(Mining.CanMine(BlockOf("argentite_ore"), ItemOf("lead_pickaxe")));
        Assert.True(Mining.CanMine(BlockOf("argentite_ore"), ItemOf("bronze_pickaxe")));
        // Gold and nickel wait for steel
        foreach (var ore in new[] { "gold_ore", "pentlandite_ore" })
        {
            Assert.False(Mining.CanMine(BlockOf(ore), ItemOf("iron_pickaxe")));
            Assert.True(Mining.CanMine(BlockOf(ore), ItemOf("steel_pickaxe")));
        }
    }

    [Fact]
    public void TheBenchTheSawAndTheTowersKitNeedNoUpgrade()
    {
        // What a stump split gives (planks) comes before any saw
        var split = new List<ushort>();
        foreach (var block in BlockType.ById)
            block?.SplitLoot?.Roll(new LootContext(0, 0, 0), split);
        var memo = new Dictionary<ushort, bool>();

        // Made without an upgrade: no crafting recipe makes it (it is cast, worked, mined or looted), a stump split
        // gives it, or one recipe needing no upgrade takes only such things
        bool Ungated(ushort id, HashSet<ushort> visiting)
        {
            if (memo.TryGetValue(id, out var known)) return known;
            var recipes = ContentRegistry.CraftingRecipes.Where(r => r.ResultId == id).ToList();
            if (recipes.Count == 0 || split.Contains(id)) return true;
            if (!visiting.Add(id)) return false;
            var ok = recipes.Any(r => !r.NeedsUpgrade
                                      && r.Ingredients.All(i => i.AcceptedIds.Any(m => Ungated(m, visiting))));
            visiting.Remove(id);
            return memo[id] = ok;
        }

        // The battle tower falls to full leather and a primitive dagger (ZoneLadderTests)
        var kit = new List<ushort> { BlockOf("workbench"), ItemOf("bronze_handsaw").Id, ItemOf("flint_knife").Id,
            ItemOf("obsidian_dagger").Id };
        kit.AddRange(Pieces.Select(piece => ItemOf($"leather_{piece}").Id));
        foreach (var id in kit)
            Assert.True(Ungated(id, []), $"{Inventory.DisplayName(id)} needs a workbench upgrade somewhere down its chain");
    }
}
