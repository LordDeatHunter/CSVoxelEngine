using System.Diagnostics.CodeAnalysis;
using VoxelEngine.Items;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic;

/// <summary>
/// The staff in an inventory's hand and its selected spell slot: the lookup every cast, the slot cycle
/// input, the server's slot selection and the HUD share, plus clearing a slot (the circle
/// screen's prediction and the server's inventory rules). Main thread only, since an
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
        stack.Set(new StaffComponent(slot));
        return true;
    }

    /// <summary>
    /// Unbinds <paramref name="slot"/> of the held staff. False, changing nothing, without a staff, for a
    /// slot the staff does not have, or for a slot that holds no spell circle.
    /// </summary>
    public static bool TryClear(Inventory inventory, int slot)
    {
        if (!TryGet(inventory, out var staff, out var stack) || slot < 0 || slot >= staff.Slots) return false;
        var circles = stack.Get<StaffCirclesComponent>();
        if (circles.CircleAt(slot) == null) return false;
        stack.Set(circles.With(slot, null));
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
        selected = ((stack.Get<StaffComponent>().Selected + step) % staff.Slots + staff.Slots) % staff.Slots;
        stack.Set(new StaffComponent(selected));
        return true;
    }
}
