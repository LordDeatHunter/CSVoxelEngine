using System.Linq;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The magmasteel tier, the volcano dungeon's gear, as relations: every piece is forged on the anvil from one metal
/// that nothing makes (it only comes out of the dungeon), and it outclasses the iron piece of the same slot, so the
/// dungeon after the battle tower is a real step up whatever the numbers are tuned to.
/// </summary>
public sealed class MagmasteelTierTests
{
    public MagmasteelTierTests() => TestContent.EnsureLoaded();

    private static GearItem[] SetPieces(string set) =>
        ItemRegistry.All.OfType<GearItem>().Where(i => i.Info.SetName == set).ToArray();

    private static float ArmorOf(GearItem piece) =>
        piece.Info.Modifiers.Where(m => m.Stat == GearStat.Armor).Sum(m => m.Value);

    [Fact]
    public void EveryPieceIsForgedFromOneMetalThatNoRecipeMakes()
    {
        var pieces = SetPieces("magmasteel");
        Assert.NotEmpty(pieces);
        // Every piece is hammered from one chain, and the chain is forged from one metal nothing crafts or forges
        var chains = pieces.Select(p => ContentRegistry.WorkRecipeForResult(p.Id)?.InputId).Distinct().ToArray();
        var chain = Assert.Single(chains);
        Assert.NotNull(chain);
        var metal = ContentRegistry.WorkRecipeForResult(chain!.Value)?.InputId;
        Assert.NotNull(metal);
        Assert.Null(ContentRegistry.RecipeForResult(metal!.Value));
        Assert.Null(ContentRegistry.WorkRecipeForResult(metal.Value));
        // The tool heads are forged from it too
        var heads = ContentRegistry.WorkRecipes.Where(r => r.InputId == metal.Value).Select(r => r.ResultId)
            .Where(id => id != chain.Value).ToArray();
        Assert.NotEmpty(heads);
    }

    [Fact]
    public void EveryPieceOutclassesTheIronPieceOfItsSlot()
    {
        var iron = SetPieces("iron");
        foreach (var piece in SetPieces("magmasteel"))
        {
            var match = iron.Where(i => i.Info.Slot == piece.Info.Slot).ToArray();
            Assert.NotEmpty(match);
            Assert.All(match, i => Assert.True(ArmorOf(piece) > ArmorOf(i),
                $"{piece.Name} is no better armor than {i.Name}"));
        }
    }

    [Fact]
    public void TheWeaponAndToolsOutclassIronAndVulcanite()
    {
        Item Item(string name) => ItemRegistry.ById[ContentRegistry.ItemIds[name]];
        Assert.True(Item("magmasteel_sword").EntityDamage > Item("iron_sword").EntityDamage);
        Assert.True(Item("magmasteel_sword").EntityDamage > Item("bone_breaker_blade").EntityDamage);
        foreach (var tool in new[] { "pickaxe", "axe" })
        {
            var magmasteel = Item("magmasteel_" + tool);
            Assert.True(magmasteel.ToolPower >= Item("vulcanite_" + tool).ToolPower);
            Assert.True(magmasteel.BlockDamage > Item("vulcanite_" + tool).BlockDamage);
        }
    }
}
