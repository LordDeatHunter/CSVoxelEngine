using System.Linq;
using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>What binding a spell costs in reagent items (<see cref="ReagentCost"/>, through <see
/// cref="HeldStaff.TryBind"/>).</summary>
public sealed class ReagentCostTests
{
    public ReagentCostTests() => TestContent.EnsureLoaded();

    // A staff with reagent sockets in hand, every part known, and its cheapest valid spell
    private static Inventory Ready(out StaffItem staff, out string[] spell)
    {
        var name = ItemRegistry.All.OfType<StaffItem>().OrderByDescending(s => s.ReagentSockets).First().SourceName;
        var inventory = StaffFixture.Holding(name, out staff, out _);
        Assert.True(staff.ReagentSockets >= 2);
        StaffFixture.KnowAll(inventory);
        spell = StaffFixture.ValidRecipe(staff).Select(p => p.Key).ToArray();
        return inventory;
    }

    private static SpellPart[] Reagents() =>
        SpellPartRegistry.All.Where(p => p.Kind == SpellPartKind.Reagent).OrderBy(p => p.Key).ToArray();

    private static string[] With(string[] spell, params SpellPart[] reagents) =>
        [.. spell, .. reagents.Select(r => r.Key)];

    [Fact]
    public void ABindSpendsEachNewReagentOnce()
    {
        var inventory = Ready(out _, out var spell);
        var reagent = Reagents()[0];
        inventory.Add(reagent.ItemId, reagent.ItemCount * 3);

        Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, reagent), creative: false));
        Assert.Equal(reagent.ItemCount * 2, inventory.CountFor(reagent.ItemId));

        // The same spell again, then with a modifier-free rebind: the reagent is already in the slot
        Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, reagent), creative: false));
        Assert.Equal(reagent.ItemCount * 2, inventory.CountFor(reagent.ItemId));
    }

    [Fact]
    public void ABindTheInventoryCannotPayChangesNothing()
    {
        var inventory = Ready(out _, out var spell);
        var reagent = Reagents().First(r => r.ItemCount > 1);
        inventory.Add(reagent.ItemId, reagent.ItemCount - 1);
        Assert.True(HeldStaff.TryBind(inventory, 0, spell, creative: false));
        Assert.True(HeldStaff.TryGet(inventory, out _, out var stack));
        var before = stack.Get<StaffComponent>();

        Assert.False(HeldStaff.TryBind(inventory, 0, With(spell, reagent), creative: false));

        Assert.Equal(before, stack.Get<StaffComponent>());
        Assert.Equal(reagent.ItemCount - 1, inventory.CountFor(reagent.ItemId));
    }
}
