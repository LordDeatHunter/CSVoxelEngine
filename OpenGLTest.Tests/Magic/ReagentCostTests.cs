using System.Linq;
using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Magic;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Magic;

/// <summary>
/// What binding a spell costs in reagent items (<see cref="ReagentCost"/>, through
/// <see cref="HeldStaff.TryBind"/>): a reagent is spent once when it enters a slot, a rebind that keeps it
/// spends nothing more, a bind the inventory cannot pay changes nothing, and creative binds for free.
/// </summary>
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
    public void ARebindOwesOnlyTheReagentsThatAreNewToTheSlot()
    {
        var inventory = Ready(out _, out var spell);
        var kept = Reagents()[0];
        var added = Reagents().First(r => r.ItemId != kept.ItemId);
        inventory.Add(kept.ItemId, kept.ItemCount);
        inventory.Add(added.ItemId, added.ItemCount);

        Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, kept), creative: false));
        Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, kept, added), creative: false));

        Assert.Equal(0, inventory.CountFor(kept.ItemId));
        Assert.Equal(0, inventory.CountFor(added.ItemId));
    }

    [Fact]
    public void AnotherSlotPaysForItsOwnReagent()
    {
        var inventory = Ready(out _, out var spell);
        var reagent = Reagents()[0];
        inventory.Add(reagent.ItemId, reagent.ItemCount);

        Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, reagent), creative: false));
        Assert.False(HeldStaff.TryBind(inventory, 1, With(spell, reagent), creative: false));

        Assert.True(HeldStaff.TryGet(inventory, out _, out var stack));
        Assert.False(stack.Get<StaffComponent>().IsBound(1));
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

    [Fact]
    public void ClearingASlotRefundsNothingAndARebindPaysAgain()
    {
        var inventory = Ready(out _, out var spell);
        var reagent = Reagents()[0];
        inventory.Add(reagent.ItemId, reagent.ItemCount * 2);

        Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, reagent), creative: false));
        Assert.True(HeldStaff.TryClear(inventory, 0));
        Assert.Equal(reagent.ItemCount, inventory.CountFor(reagent.ItemId));

        Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, reagent), creative: false));
        Assert.Equal(0, inventory.CountFor(reagent.ItemId));
    }

    [Fact]
    public void CreativeBindsReagentsForFree()
    {
        var inventory = Ready(out _, out var spell);
        var reagent = Reagents()[0];

        Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, reagent), creative: true));

        Assert.Equal(0, inventory.CountFor(reagent.ItemId));
    }

    [Fact]
    public void AStaffTakesOnlyAsManyReagentsAsItHasSockets()
    {
        foreach (var staff in ItemRegistry.All.OfType<StaffItem>())
        {
            var inventory = StaffFixture.Holding(staff.SourceName, out _, out _);
            var spell = StaffFixture.ValidRecipe(staff).Select(p => p.Key).ToArray();
            var reagents = Reagents();
            Assert.True(reagents.Length > staff.ReagentSockets);

            Assert.True(HeldStaff.TryBind(inventory, 0, With(spell, reagents[..staff.ReagentSockets]), creative: true));
            Assert.False(HeldStaff.TryBind(inventory, 0, With(spell, reagents[..(staff.ReagentSockets + 1)]), creative: true));
        }
    }
}
