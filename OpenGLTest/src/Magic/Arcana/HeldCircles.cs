using System.Collections.Generic;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// Binding a spell circle to the staff in an inventory's hand: the circle screen's prediction and the server's
/// inventory rule alike. <see cref="TryBind"/> is <see cref="CircleBinding.TryBind"/> against the player's own study
/// and orbs (<see cref="InventoryOrbLedger"/>); on success the slot holds the circle and nothing else, so an old spell
/// bound there is unbound. <see cref="Judge"/> answers the same question and changes nothing.
/// </summary>
internal static class HeldCircles
{
    /// <summary>The circles on the staff in hand; none without a staff.</summary>
    public static StaffCirclesComponent Of(Inventory inventory) =>
        HeldStaff.TryGet(inventory, out _, out var stack) ? stack.Get<StaffCirclesComponent>() : default;

    /// <summary>What <see cref="TryBind"/> would answer, changing nothing.</summary>
    public static CircleVerdict Judge(Inventory inventory, int slot, SpellCircle circle, bool creative)
    {
        if (!HeldStaff.TryGet(inventory, out var staff, out var stack)) return CircleVerdict.NotAnArcanaStaff;
        return CircleBinding.TryBind(staff, stack.Get<StaffCirclesComponent>(), slot, circle, inventory.Arcana,
            new DryLedger(new InventoryOrbLedger(inventory)), creative, out _);
    }

    /// <summary>
    /// Binds <paramref name="circle"/> into <paramref name="slot"/> of the held staff: the filled orbs are spent and
    /// the empty ones come back (nothing in creative). Any verdict but Ok changed nothing.
    /// </summary>
    public static CircleVerdict TryBind(Inventory inventory, int slot, SpellCircle circle, bool creative)
    {
        if (!HeldStaff.TryGet(inventory, out var staff, out var stack)) return CircleVerdict.NotAnArcanaStaff;
        var verdict = CircleBinding.TryBind(staff, stack.Get<StaffCirclesComponent>(), slot, circle, inventory.Arcana,
            new InventoryOrbLedger(inventory), creative, out var bound);
        if (verdict != CircleVerdict.Ok) return verdict;
        stack.Set(bound);
        var spells = stack.Get<StaffComponent>();
        if (spells.IsBound(slot)) stack.Set(StaffBinding.Clear(staff, spells, slot));
        return verdict;
    }

    // Counts and room as the real ledger has them, with nothing ever applied
    private sealed class DryLedger(IOrbLedger inner) : IOrbLedger
    {
        public int CountOf(OrbItem orb) => inner.CountOf(orb);

        public bool Fits(IReadOnlyDictionary<OrbItem, int> delta) => inner.Fits(delta);

        public void Apply(IReadOnlyDictionary<OrbItem, int> delta) { }
    }
}
