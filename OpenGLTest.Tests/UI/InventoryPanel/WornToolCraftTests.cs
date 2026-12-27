using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>
/// A recipe that wears a tool instead of using it up (<see cref="CraftingRecipe.Ingredient.IsTool"/>): a craft spends its uses and leaves the tool in the pack, a batch spends them all at once over as many tools as
/// it takes, the most worn first, one that runs out is gone, and no craft, nor the craft card's session, goes past the
/// uses that are left.
/// </summary>
public sealed class WornToolCraftTests
{
    public WornToolCraftTests() => TestContent.EnsureLoaded();

    // The assembler's wire, whose cutter is an ingredient, as a recipe of the pack's
    private static readonly CraftingRecipe Recipe = Wire();

    private static CraftingRecipe Wire()
    {
        TestContent.EnsureLoaded();
        var wire = MachineRecipes.For(MachineKind.Assemble).First(r => r.Ingredients?.Any(i => i.IsTool) == true);
        return new CraftingRecipe(wire.Name, wire.ResultId, wire.ResultCount, [.. wire.Ingredients!]);
    }

    private static CraftingRecipe.Ingredient Tool => Recipe.Ingredients.Single(i => i.IsTool);

    // A pack with enough of everything but the tool, and this many tools
    private static Inventory Pack(int tools)
    {
        var pack = Inventory.Empty();
        foreach (var ingredient in Recipe.Ingredients.Where(i => !i.IsTool))
            pack.Add(ingredient.AcceptedIds[0], ingredient.Count * 10);
        for (var i = 0; i < tools; i++) pack.Add(Tool.AcceptedIds[0], 1);
        return pack;
    }

    private static int[] UsesLeft(Inventory pack) => pack.Tools.Where(t => Tool.Accepts(t.DefinitionId))
        .Select(t => t.Get<DurabilityComponent>().UsesLeft).ToArray();

    [Fact]
    public void ABatchWearsTheMostWornToolOutBeforeItBeginsTheNext()
    {
        var pack = Pack(2);
        var worn = pack.Tools.First(t => Tool.Accepts(t.DefinitionId));
        var full = worn.Get<DurabilityComponent>().UsesLeft;
        pack.DamageTool(worn.InstanceId, full - 2 * Tool.Wear);
        Assert.True(pack.TryCraft(Recipe, 3, null));
        Assert.Equal([full - Tool.Wear], UsesLeft(pack));
        Assert.Equal(Recipe.ResultCount * 3, pack.CountFor(Recipe.ResultId));
    }

    [Fact]
    public void NoBatchGoesPastTheUsesThatAreLeft()
    {
        var pack = Pack(1);
        var tool = pack.Tools.First(t => Tool.Accepts(t.DefinitionId));
        pack.DamageTool(tool.InstanceId, tool.Get<DurabilityComponent>().UsesLeft - 2 * Tool.Wear);
        Assert.False(pack.TryCraft(Recipe, 3, null));

        var session = new CraftingSession();
        session.Select(Recipe);
        Assert.Equal(2, session.MaxBatchAffordable(pack));
        session.SetBatch(2);
        session.AutoFeed(pack);
        Assert.True(session.IsReady(pack), session.StatusLine(pack));
        Assert.True(session.Craft(pack));
        Assert.Empty(UsesLeft(pack));
        session.AutoFeed(pack);
        Assert.False(session.IsReady(pack));
    }
}
