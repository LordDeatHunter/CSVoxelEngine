using System.Linq;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Power;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Power;

/// <summary>
/// An assembler's craft out of its chests loses and doubles nothing (<see cref="AssemblerStock"/>): short of any ingredient
/// it takes none, and a tool the recipe wears stays in its slot until its uses run out.
/// </summary>
public sealed class AssemblerStockTests
{
    public AssemblerStockTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ACraftTakesEverythingOrNothingAndWearsTheToolUntilItBreaks()
    {
        var recipe = ContentRegistry.CraftingRecipes.First(r => r.Ingredients.Any(i => i.IsTool));
        var tool = recipe.Ingredients.Single(i => i.IsTool);
        var plate = recipe.Ingredients.Single(i => !i.IsTool);
        var chest = new ChestState(4);
        ChestTransfer.Place(chest, plate.AcceptedIds[0], plate.Count * 3);
        Assert.False(AssemblerStock.TrySpend([chest], recipe.Ingredients));
        Assert.Equal(plate.Count * 3, chest.CountOf(plate.AcceptedIds[0]));

        var pack = Inventory.Empty();
        pack.Add(tool.AcceptedIds[0], 1);
        var worn = pack.Tools.Single();
        worn.Damage(worn.Get<DurabilityComponent>().UsesLeft - 2 * tool.Wear);
        var slot = chest.FirstEmpty();
        chest.Set(slot, new ChestSlot(tool.AcceptedIds[0], 1, worn));
        Assert.True(AssemblerStock.TrySpend([chest], recipe.Ingredients));
        Assert.False(chest[slot].IsEmpty);
        Assert.True(AssemblerStock.TrySpend([chest], recipe.Ingredients));
        Assert.True(chest[slot].IsEmpty);
        Assert.False(AssemblerStock.TrySpend([chest], recipe.Ingredients));
        Assert.Equal(plate.Count, chest.CountOf(plate.AcceptedIds[0]));
    }
}
