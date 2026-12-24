using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using VoxelEngine.Content.Spells;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic;

/// <summary>
/// The staff in an inventory's hand and its selected spell slot: the lookup every cast, the slot cycle
/// input, the server's slot selection and the HUD share, plus binding and clearing a slot (the spell
/// table's prediction and the server's inventory rules). Main thread only, since an
/// <see cref="ItemStack"/>'s components live in a plain dictionary.
/// </summary>
internal static class HeldStaff
{
    /// <summary>The held staff and its live tool stack; false when the hand holds no staff.</summary>
    public static bool TryGet(Inventory inventory, [NotNullWhen(true)] out StaffItem? staff,
        [NotNullWhen(true)] out ItemStack? stack)
    {
        staff = inventory.HeldItem as StaffItem;
        stack = null;
        if (staff == null || !inventory.TryGetToolStack(inventory.SelectedToolInstance, out stack))
        {
            staff = null;
            return false;
        }
        return true;
    }

    /// <summary>The held staff's selected slot, or -1 without a staff in hand.</summary>
    public static int SelectedSlot(Inventory inventory) =>
        TryGet(inventory, out _, out var stack) ? stack.Get<StaffComponent>().Selected : -1;

    /// <summary>
    /// Selects <paramref name="slot"/> on the held staff. False, changing nothing, without a staff or for
    /// a slot the staff does not have (checked here, rather than clamped).
    /// </summary>
    public static bool TrySelect(Inventory inventory, int slot)
    {
        if (!TryGet(inventory, out var staff, out var stack) || slot < 0 || slot >= staff.Slots) return false;
        stack.Set(StaffBinding.Select(staff, stack.Get<StaffComponent>(), slot));
        return true;
    }

    /// <summary>
    /// Binds the design <paramref name="keys"/> spell (<see cref="SpellDesign.Keys"/>) into
    /// <paramref name="slot"/> of the held staff. False, changing nothing, without a staff in hand, for no
    /// keys, a key this run does not know, a part the player does not know (<see cref="KnownSpellParts"/>;
    /// creative knows every part), reagent items the inventory does not hold (<see cref="ReagentCost"/>; free
    /// in creative), or a design <see cref="StaffBinding.TryBind"/> refuses (slot range, the staff's tags,
    /// stage limit and sockets, validity). A bind spends the reagents that are new to the slot.
    /// </summary>
    public static bool TryBind(Inventory inventory, int slot, IReadOnlyList<string> keys, bool creative)
    {
        if (!TryGet(inventory, out var staff, out var stack) || keys.Count == 0) return false;
        if (!SpellDesign.TryParse(keys, out var design, out _)) return false;
        foreach (var part in design.AllParts)
            if (!KnownSpellParts.Knows(inventory, part, creative)) return false;

        var component = stack.Get<StaffComponent>();
        var bound = SpellDesign.TryParse(component.PartsAt(slot), out var current, out _) && component.IsBound(slot)
            ? current
            : null;
        var owed = ReagentCost.Owed(design, bound);
        if (!creative && !ReagentCost.CanPay(inventory, owed)) return false;
        if (!StaffBinding.TryBind(staff, component, slot, design, out var result, out _)) return false;

        if (!creative) ReagentCost.Pay(inventory, owed);
        stack.Set(result);
        // A slot holds an old spell or a circle, never both
        var circles = stack.Get<StaffCirclesComponent>();
        if (circles.CircleAt(slot) != null) stack.Set(circles.With(slot, null));
        return true;
    }

    /// <summary>
    /// Unbinds <paramref name="slot"/> of the held staff. False, changing nothing, without a staff, for a
    /// slot the staff does not have, or for a slot that holds neither a recipe nor a spell circle.
    /// </summary>
    public static bool TryClear(Inventory inventory, int slot)
    {
        if (!TryGet(inventory, out var staff, out var stack) || slot < 0 || slot >= staff.Slots) return false;
        var component = stack.Get<StaffComponent>();
        var circles = stack.Get<StaffCirclesComponent>();
        if (!component.IsBound(slot) && circles.CircleAt(slot) == null) return false;
        if (component.IsBound(slot)) stack.Set(StaffBinding.Clear(staff, component, slot));
        if (circles.CircleAt(slot) != null) stack.Set(circles.With(slot, null));
        return true;
    }

    /// <summary>
    /// Moves the held staff's selected slot by <paramref name="step"/>, wrapping both ways, and hands back
    /// the new selection. False with -1, changing nothing, without a staff or for a step of 0.
    /// </summary>
    public static bool TryCycle(Inventory inventory, int step, out int selected)
    {
        selected = -1;
        if (step == 0 || !TryGet(inventory, out var staff, out var stack)) return false;
        var cycled = StaffBinding.Cycle(staff, stack.Get<StaffComponent>(), step);
        stack.Set(cycled);
        selected = cycled.Selected;
        return true;
    }
}
