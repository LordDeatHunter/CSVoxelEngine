using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// What hunting the wild animals pays: every species drops something, and only items; meat is food only
/// once a campfire has cooked it; and a feather fletches more arrows than a bone (what a hide becomes is
/// <see cref="LeatherChainTests"/>).
/// </summary>
public sealed class WildlifeDropTests
{
    public WildlifeDropTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryWildAnimalDropsItemsOfItsOwn()
    {
        foreach (var name in WildlifeSpecies.Names)
        {
            var table = EntityRegistry.Require(name).LootTable;
            var kind = WildlifeSpecies.KindOf(name)!.Value;
            // A critter may drop nothing (a firefly, a butterfly: most do), nor does the shrine fox, which vanishes when hurt and
            // gives through its cache; every other animal drops something of its own, and whatever anything drops is an item
            if (table == null && (WildlifeSpecies.IsCritter(kind) || kind == WildlifeKind.ShrineFox)) continue;
            Assert.True(table != null, $"{name} has no loot table");
            var drops = table!.AllEntries().Where(e => !e.IsEmpty).ToArray();
            Assert.NotEmpty(drops);
            Assert.All(drops, entry => Assert.True(ItemRegistry.IsItem(entry.Item), $"{name} drops a block (id {entry.Item})"));
        }
    }

    [Fact]
    public void MeatIsFoodOnlyOnceCooked()
    {
        var cooked = 0;
        foreach (var name in WildlifeSpecies.Names)
        foreach (var entry in EntityRegistry.Require(name).LootTable?.AllEntries() ?? [])
        {
            if (ContentRegistry.CookRecipeForInput(entry.Item) is not { } recipe) continue;
            cooked++;
            var raw = ItemRegistry.TryGet(entry.Item)!;
            Assert.Equal(ItemUseAction.None, raw.UseAction);
            var food = Assert.IsType<HealItem>(ItemRegistry.TryGet(recipe.ResultId));
            Assert.True(food.Heals > 0);
            // Nothing cooks the cooked meat again
            Assert.Null(ContentRegistry.CookRecipeForInput(recipe.ResultId));
        }
        Assert.True(cooked > 0, "no animal drops anything a campfire cooks");
    }

    [Fact]
    public void AFeatherFletchesMoreArrowsThanABone()
    {
        var bone = ContentRegistry.RecipeByName("flint_arrow")!;
        var feather = ContentRegistry.RecipeByName("flint_arrow_from_feather")!;

        Assert.Equal(bone.ResultId, feather.ResultId);
        Assert.Equal(bone.Ingredients.Sum(i => i.Count), feather.Ingredients.Sum(i => i.Count));
        Assert.True(feather.ResultCount > bone.ResultCount);
    }
    [Fact]
    public void AStackSavedUnderAnItemsFormerNameStillResolves()
    {
        // The crow's feather became the shared feather: a save that names the old item gets today's
        Assert.True(VoxelEngine.Saves.SaveNames.TryResolve("item/feather", out var feather));
        Assert.True(VoxelEngine.Saves.SaveNames.TryResolve("item/crow_feather", out var former));
        Assert.Equal(feather, former);
        Assert.False(VoxelEngine.Saves.SaveNames.TryResolve("item/no_such_item_ever", out _));
    }
}
