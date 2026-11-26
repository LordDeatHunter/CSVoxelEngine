using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Tool-worked crafting (a recipe's <c>tool</c> tag, the saw): the craft needs a carried member of the tag, which loses one
/// durability per craft instead of being spent, a batch is capped by what one tool has left, and the last use breaks it.
/// </summary>
public sealed class SawingTests
{
    public SawingTests() => TestContent.EnsureLoaded();

    private static ushort Saw => ContentRegistry.RequireItem("bronze_handsaw").Id;
    private static ushort Plank => ContentRegistry.RequireItem("plank").Id;
    private static ushort Log => ContentRegistry.RequireBlock("oak_log").Id;
    private static CraftingRecipe Sawing => ContentRegistry.RecipeByName("plank")!;

    private static int SawInstance(Inventory inventory) =>
        Assert.Single(inventory.ToolEntries(), t => t.ItemId == Saw).InstanceId;

    [Fact]
    public void SawingNeedsASawAndWearsItInsteadOfSpendingIt()
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(Log, 2));
        Assert.True(Sawing.NeedsTool);
        Assert.False(inventory.CanCraft(Sawing));
        Assert.False(inventory.TryCraft(Sawing));
        Assert.Equal(2, inventory.CountFor(Log));

        Assert.True(inventory.Add(Saw));
        var saw = SawInstance(inventory);
        var before = inventory.ToolDurabilityLeft(saw)!.Value;
        Assert.True(inventory.TryCraft(Sawing));

        Assert.Equal(1, inventory.CountFor(Log));
        Assert.Equal(Sawing.ResultCount, inventory.CountFor(Plank));
        Assert.Equal(before - 1, inventory.ToolDurabilityLeft(saw));
    }

    [Fact]
    public void ABatchSpendsOneDurabilityPerCraftAndTheLastUseBreaksTheSaw()
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(Saw));
        var saw = SawInstance(inventory);
        var uses = inventory.ToolDurabilityLeft(saw)!.Value;
        // Wear it down to three uses
        inventory.DamageTool(saw, uses - 3);
        Assert.True(inventory.Add(Log, 5));

        Assert.False(inventory.CanCraftBatch(Sawing, 4, null));
        Assert.True(inventory.TryCraft(Sawing, 2, null));
        Assert.Equal(1, inventory.ToolDurabilityLeft(saw));
        Assert.True(inventory.TryCraft(Sawing, 1, null));

        Assert.Equal(0, inventory.ToolItemId(saw));
        Assert.Equal(2, inventory.CountFor(Log));
        Assert.False(inventory.CanCraft(Sawing));
    }

    [Fact]
    public void TheMostWornSawThatCoversTheBatchWorksIt()
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(Saw));
        Assert.True(inventory.Add(Saw));
        var saws = inventory.ToolEntries().Where(t => t.ItemId == Saw).Select(t => t.InstanceId).ToArray();
        var worn = saws[0];
        var fresh = saws[1];
        var full = inventory.ToolDurabilityLeft(fresh)!.Value;
        inventory.DamageTool(worn, full - 2);
        Assert.True(inventory.Add(Log, 3));

        // Two crafts fit the worn saw, which breaks on them; the fresh one is untouched
        Assert.True(inventory.TryCraft(Sawing, 2, null));
        Assert.Equal(0, inventory.ToolItemId(worn));
        Assert.Equal(full, inventory.ToolDurabilityLeft(fresh));
    }

    [Fact]
    public void EveryToolRecipeNamesDurableTools()
    {
        var toolRecipes = ContentRegistry.CraftingRecipes.Where(r => r.NeedsTool).ToArray();
        Assert.NotEmpty(toolRecipes);
        foreach (var recipe in toolRecipes)
        {
            Assert.NotEmpty(recipe.ToolIds);
            foreach (var id in recipe.ToolIds)
                Assert.True(ItemRegistry.TryGet(id)?.MaxDurability > 0, $"{recipe.Name}: tool {id} has no durability");
        }
    }

    [Fact]
    public void SawingALogYieldsWhatSplittingItOnAStumpDoes()
    {
        // The saw is a convenience, not a better yield: a log cut anywhere gives the planks its stump split gives
        var split = BlockType.ById[Log]!.SplitLoot!;
        var rolled = new System.Collections.Generic.List<ushort>();
        split.Roll(new VoxelEngine.Content.Loot.LootContext(0, 0, 0), rolled);
        Assert.Equal(rolled.Count(id => id == Plank), Sawing.ResultCount);
    }
}
