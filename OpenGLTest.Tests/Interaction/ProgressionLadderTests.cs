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
/// workbench upgrades never lock a rung below them: the bench, the handsaw and the kit that reaches the Skeleton King
/// are all made without one.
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
    }

    [Fact]
    public void TheBenchTheSawAndTheKitThatReachesTheKingNeedNoUpgrade()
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

        var kit = new List<ushort> { BlockOf("workbench"), ItemOf("bronze_handsaw").Id };
        foreach (var metal in Ladder.TakeWhile(m => m != "silver"))
            kit.AddRange(new[] { $"{metal}_pickaxe", $"{metal}_sword" }
                .Where(n => ContentRegistry.ItemIds.ContainsKey(n)).Select(n => ItemOf(n).Id));
        foreach (var metal in ArmorLadder.TakeWhile(m => m != "iron"))
            kit.AddRange(Pieces.Select(piece => ItemOf($"{metal}_{piece}").Id));
        foreach (var id in kit)
            Assert.True(Ungated(id, []), $"{Inventory.DisplayName(id)} needs a workbench upgrade somewhere down its chain");
    }
}
